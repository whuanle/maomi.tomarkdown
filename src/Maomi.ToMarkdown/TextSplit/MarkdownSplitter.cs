using System;
using System.Collections.Generic;
using System.Text;

namespace Maomi.ToMarkdown.TextSplit;

/// <summary>
/// Markdown 感知分片：保护围栏代码块不被切碎，其余文本按块结构切分。
/// </summary>
internal static class MarkdownSplitter
{
    private static readonly string[] MarkdownSeparators =
    {
        "\r\n\r\n", "\n\n", "\r\n", "\n",
        "## ", "### ", "#### ", "##### ", "###### ", "# ",
        "。", "！", "？", "；", ". ", "! ", "? ", ".", "!", "?", ";",
        ", ", "，", " ",
        "",
    };

    public static IReadOnlyList<TextChunk> Split(string text, int chunkSize, int chunkOverlap, OverlapUnit overlapUnit, ITextSizeCounter sizeCounter)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<TextChunk>();
        }

        if (chunkSize <= 0)
        {
            throw new ArgumentException("Chunk size must be positive.", nameof(chunkSize));
        }

        if (chunkOverlap < 0)
        {
            throw new ArgumentException("Chunk overlap cannot be negative.", nameof(chunkOverlap));
        }

        var atoms = BuildAtoms(text);
        var baseChunks = PackAtoms(text, atoms, chunkSize, sizeCounter);
        TextSplittingExtensions.FinalizeInternal(text, baseChunks, chunkOverlap, overlapUnit);
        return baseChunks;
    }

    private struct Atom
    {
        public string Text;
        public int Start;
        public int End;
        public bool Atomic;
    }

    // ------------------------------------------------
    //  构建原子（普通文本段 / 围栏代码块）
    // ------------------------------------------------

    private static List<Atom> BuildAtoms(string text)
    {
        var atoms = new List<Atom>();
        var lines = EnumerateLines(text);

        var normal = new StringBuilder();
        int normalStart = -1;

        var code = new StringBuilder();
        int codeStart = -1;
        string? fenceMarker = null;
        bool inFence = false;

        foreach (var line in lines)
        {
            if (inFence)
            {
                code.Append(text, line.Start, line.Length);
                if (IsFence(line.Text, line.Length, fenceMarker!))
                {
                    atoms.Add(new Atom { Text = code.ToString(), Start = codeStart, End = line.Start + line.Length, Atomic = true });
                    inFence = false;
                    fenceMarker = null;
                    code.Clear();
                }

                continue;
            }

            if (TryGetFenceMarker(line.Text, line.Length, out var marker))
            {
                FlushNormal(atoms, ref normal, ref normalStart);
                fenceMarker = marker;
                inFence = true;
                code.Clear();
                code.Append(text, line.Start, line.Length);
                codeStart = line.Start;
                continue;
            }

            if (normalStart < 0)
            {
                normalStart = line.Start;
            }

            normal.Append(text, line.Start, line.Length);
        }

        if (inFence)
        {
            atoms.Add(new Atom { Text = code.ToString(), Start = codeStart, End = text.Length, Atomic = true });
        }
        else
        {
            FlushNormal(atoms, ref normal, ref normalStart);
        }

        return atoms;
    }

    private static void FlushNormal(List<Atom> atoms, ref StringBuilder normal, ref int normalStart)
    {
        if (normalStart >= 0 && normal.Length > 0)
        {
            atoms.Add(new Atom { Text = normal.ToString(), Start = normalStart, End = normalStart + normal.Length, Atomic = false });
        }

        normal.Clear();
        normalStart = -1;
    }

    private static bool TryGetFenceMarker(string lineText, int length, out string? marker)
    {
        marker = null;
        var trimmed = lineText.TrimEnd('\r', '\n');
        var content = trimmed.TrimStart(' ');
        if (content.Length == 0)
        {
            return false;
        }

        char c = content[0];
        if (c != '`' && c != '~')
        {
            return false;
        }

        int i = 0;
        while (i < content.Length && content[i] == c)
        {
            i++;
        }

        if (i < 3)
        {
            return false;
        }

        marker = new string(c, i);
        return true;
    }

    private static bool IsFence(string lineText, int length, string marker)
    {
        var trimmed = lineText.TrimEnd('\r', '\n');
        var content = trimmed.TrimStart(' ');
        if (content.Length < marker.Length)
        {
            return false;
        }

        for (int i = 0; i < marker.Length; i++)
        {
            if (content[i] != marker[i])
            {
                return false;
            }
        }

        for (int i = marker.Length; i < content.Length; i++)
        {
            if (!char.IsWhiteSpace(content[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static List<(int Start, int Length, string Text)> EnumerateLines(string text)
    {
        var lines = new List<(int, int, string)>();
        int start = 0;
        int n = text.Length;

        for (int i = 0; i < n; i++)
        {
            if (text[i] == '\n')
            {
                int len = i - start + 1;
                lines.Add((start, len, text.Substring(start, len)));
                start = i + 1;
            }
            else if (text[i] == '\r' && i + 1 < n && text[i + 1] == '\n')
            {
                int len = i - start + 2;
                lines.Add((start, len, text.Substring(start, len)));
                start = i + 2;
                i++;
            }
        }

        if (start < n)
        {
            int len = n - start;
            lines.Add((start, len, text.Substring(start, len)));
        }

        return lines;
    }

    // ------------------------------------------------
    //  贪婪打包成基础分块
    // ------------------------------------------------

    private static List<TextChunk> PackAtoms(string text, List<Atom> atoms, int chunkSize, ITextSizeCounter sizeCounter)
    {
        var result = new List<TextChunk>();
        var curAtoms = new List<Atom>();
        int curSize = 0;
        int curStart = -1;
        int curEnd = -1;

        foreach (var atom in atoms)
        {
            int atomSize = sizeCounter.Count(atom.Text);

            if (atomSize <= chunkSize)
            {
                if (curAtoms.Count > 0 && curSize + atomSize > chunkSize)
                {
                    FlushPack(result, curAtoms, curStart, curEnd);
                    curAtoms.Clear();
                    curSize = 0;
                }

                if (curAtoms.Count == 0)
                {
                    curStart = atom.Start;
                }

                curAtoms.Add(atom);
                curSize += atomSize;
                curEnd = atom.End;
                continue;
            }

            // 单个原子超过 chunkSize
            if (curAtoms.Count > 0)
            {
                FlushPack(result, curAtoms, curStart, curEnd);
                curAtoms.Clear();
                curSize = 0;
            }

            if (atom.Atomic)
            {
                OverageCodeChunks(result, atom, chunkSize, sizeCounter);
            }
            else
            {
                result.AddRange(TextSplittingExtensions.SplitRecursivelyInternal(atom.Text, chunkSize, MarkdownSeparators, 0, atom.Start, sizeCounter));
            }
        }

        if (curAtoms.Count > 0)
        {
            FlushPack(result, curAtoms, curStart, curEnd);
        }

        return result;
    }

    private static void FlushPack(List<TextChunk> result, List<Atom> curAtoms, int curStart, int curEnd)
    {
        var sb = new StringBuilder();
        foreach (var a in curAtoms)
        {
            sb.Append(a.Text);
        }

        result.Add(new TextChunk
        {
            Text = sb.ToString(),
            ChunkText = sb.ToString(),
            StartPosition = curStart + 1,
            EndPosition = curEnd,
            SeparatorUsed = string.Empty,
        });
    }

    private static void OverageCodeChunks(List<TextChunk> result, Atom atom, int chunkSize, ITextSizeCounter sizeCounter)
    {
        var sb = new StringBuilder();
        int bufSize = 0;
        int bufStart = -1;
        int bufLen = 0;
        var lines = EnumerateLines(atom.Text);

        foreach (var line in lines)
        {
            int lineSize = sizeCounter.Count(line.Text);

            if (bufLen > 0 && bufSize + lineSize > chunkSize)
            {
                result.Add(new TextChunk
                {
                    Text = sb.ToString(),
                    ChunkText = sb.ToString(),
                    StartPosition = atom.Start + bufStart + 1,
                    EndPosition = atom.Start + bufStart + bufLen,
                    SeparatorUsed = string.Empty,
                });

                sb.Clear();
                bufStart = line.Start;
                bufSize = 0;
                bufLen = 0;
            }

            if (bufStart < 0)
            {
                bufStart = line.Start;
            }

            sb.Append(line.Text);
            bufSize += lineSize;
            bufLen += line.Length;
        }

        if (bufLen > 0)
        {
            result.Add(new TextChunk
            {
                Text = sb.ToString(),
                ChunkText = sb.ToString(),
                StartPosition = atom.Start + bufStart + 1,
                EndPosition = atom.Start + bufStart + bufLen,
                SeparatorUsed = string.Empty,
            });
        }
    }
}
