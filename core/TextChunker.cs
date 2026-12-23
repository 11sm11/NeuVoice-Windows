using System.Text;

namespace NeuVoice.Core;

public static class TextChunker
{
    private static readonly HashSet<char> SentenceDelims = ['.', '!', '?', '\u3002', '\uFF01', '\uFF1F', '\u2026'];
    private static readonly HashSet<char> ClauseDelims = [',', ';', ':', '\uFF0C', '\uFF1B', '\uFF1A', '\u3001'];
    private static readonly HashSet<char> ClosingPunct = ['"', '\'', ')', ']', '}', '\u201D', '\u2019', '\u300D', '\u300F', '\uFF09'];

    public static List<string> Chunk(string? input, int maxChars = 200)
    {
        if (maxChars < 20) maxChars = 20;
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(input)) return result;

        var paragraphs = input.Split('\n');
        foreach (var rawPara in paragraphs)
        {
            var para = rawPara.Trim();
            if (para.Length == 0) continue;
            var sentences = SplitByDelimiters(para, SentenceDelims);
            PackUnits(sentences, maxChars, result);
        }
        return result;
    }

    private static void PackUnits(List<string> units, int maxChars, List<string> output)
    {
        var cur = new StringBuilder();
        foreach (var unit in units)
        {
            if (unit.Length == 0) continue;
            if (unit.Length > maxChars)
            {
                if (cur.Length > 0)
                {
                    output.Add(cur.ToString());
                    cur.Clear();
                }
                var clauses = SplitByDelimiters(unit, ClauseDelims);
                if (clauses.Count > 1)
                {
                    foreach (var c in clauses)
                    {
                        if (c.Length <= maxChars)
                        {
                            AppendOrFlush(cur, c, maxChars, output);
                        }
                        else
                        {
                            if (cur.Length > 0)
                            {
                                output.Add(cur.ToString());
                                cur.Clear();
                            }
                            output.AddRange(SplitWordsOrHard(c, maxChars));
                        }
                    }
                }
                else
                {
                    output.AddRange(SplitWordsOrHard(unit, maxChars));
                }
                continue;
            }
            AppendOrFlush(cur, unit, maxChars, output);
        }
        if (cur.Length > 0) output.Add(cur.ToString());
    }

    private static void AppendOrFlush(StringBuilder cur, string piece, int maxChars, List<string> output)
    {
        if (cur.Length == 0)
        {
            cur.Append(piece);
            return;
        }
        bool needSpace = !(IsCjk(cur[cur.Length - 1]) || IsCjk(piece[0]));
        int extra = needSpace ? 1 : 0;
        if (cur.Length + extra + piece.Length <= maxChars)
        {
            if (needSpace) cur.Append(' ');
            cur.Append(piece);
        }
        else
        {
            output.Add(cur.ToString());
            cur.Clear();
            cur.Append(piece);
        }
    }

    private static List<string> SplitByDelimiters(string text, HashSet<char> delims)
    {
        var outList = new List<string>();
        var buf = new StringBuilder();
        int i = 0;
        while (i < text.Length)
        {
            char ch = text[i];
            buf.Append(ch);
            if (delims.Contains(ch))
            {
                int j = i + 1;
                while (j < text.Length && (delims.Contains(text[j]) || ClosingPunct.Contains(text[j])))
                {
                    buf.Append(text[j]);
                    j++;
                }
                bool isInlineNumber = (ch == '.' || ch == ':' || ch == ',') &&
                                      i > 0 && char.IsDigit(text[i - 1]) &&
                                      j < text.Length && char.IsDigit(text[j]);
                if (!isInlineNumber)
                {
                    var piece = buf.ToString().Trim();
                    if (piece.Length > 0) outList.Add(piece);
                    buf.Clear();
                }
                i = j;
            }
            else
            {
                i++;
            }
        }
        var tail = buf.ToString().Trim();
        if (tail.Length > 0) outList.Add(tail);
        return outList;
    }

    private static List<string> SplitWordsOrHard(string text, int maxChars)
    {
        var outList = new List<string>();
        int i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            if (i >= text.Length) break;
            if (text.Length - i <= maxChars)
            {
                var tail = text.Substring(i).Trim();
                if (tail.Length > 0) outList.Add(tail);
                break;
            }
            int limit = i + maxChars;
            int split = limit;
            for (int k = limit; k > i + maxChars / 2; k--)
            {
                if (char.IsWhiteSpace(text[k - 1]))
                {
                    split = k;
                    break;
                }
            }
            var piece = text.Substring(i, split - i).Trim();
            if (piece.Length > 0) outList.Add(piece);
            i = split;
        }
        return outList;
    }

    private static bool IsCjk(char ch)
    {
        int c = ch;
        return (c >= 0x3040 && c <= 0x30FF) ||
               (c >= 0x3400 && c <= 0x4DBF) ||
               (c >= 0x4E00 && c <= 0x9FFF) ||
               (c >= 0xAC00 && c <= 0xD7AF);
    }
}
