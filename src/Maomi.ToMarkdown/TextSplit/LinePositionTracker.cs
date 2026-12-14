namespace Maomi.ToMarkdown.TextSplit;

// 调用者按原文顺序查询零基偏移量。换行符本身仍属于上一行。
internal sealed class LinePositionTracker(string text)
{
    private int _offset;
    private int _line = 1;
    private int _lineStart;

    public (int Line, int Column) At(int position)
    {
        var span = text.AsSpan(_offset, position - _offset);
        int lastNewline = span.LastIndexOf('\n');
        if (lastNewline >= 0)
        {
            _line += 1 + span[..lastNewline].Count('\n');
            _lineStart = _offset + lastNewline + 1;
        }

        _offset = position;
        return (_line, position - _lineStart + 1);
    }
}
