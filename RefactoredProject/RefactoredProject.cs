#pragma warning disable CS8625 

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace RefactoredProject
{
    public enum TokenType
    {
        NUMBER_DEC, NUMBER_FLOAT, NUMBER_HEX, NUMBER_OCT,
        STRING, CHAR, PREPROCESSOR, COMMENT, KEYWORD,
        OPERATOR, DELIM, IDENT, ERROR, END_OF_FILE
    }

    public record Frag(string Lex, int Line, int Col);
    public record Token(TokenType Type, string Lexeme, int Line, int Col);

    public interface IFileReader
    {
        string ReadText(string filePath);
        bool Exists(string filePath);
    }

    public class PhysicalFileReader : IFileReader
    {
        public string ReadText(string filePath) => File.ReadAllText(filePath);
        public bool Exists(string filePath) => File.Exists(filePath);
    }

    public class LexerService
    {
        private readonly IFileReader _fileReader;

        private static readonly string[] kTwoCharOps = { "<=", ">=", "<>", "+=", "-=", "*=", "/=", "\\=", "^=", "&=" };
        private static readonly string kOneCharOps = "+-*/\\^=<>";
        private static readonly string kDelims = "(),.:[];";
        private static readonly HashSet<string> kKeywords = new(StringComparer.OrdinalIgnoreCase)
        {
            "IF","THEN","ELSE","ELSEIF","END","ENDIF","SELECT","CASE","FOR","TO","NEXT",
            "STEP","WHILE","WEND","DO","LOOP","UNTIL","EXIT","TRY","CATCH","FINALLY",
            "DIM","AS","CONST","STATIC","NEW","CLASS","MODULE","STRUCTURE","PUBLIC","PRIVATE",
            "BOOLEAN","BYTE","INTEGER","LONG","SINGLE","DOUBLE","DECIMAL","STRING","CHAR"
        };
        private static readonly HashSet<string> kWordOperators = new(StringComparer.OrdinalIgnoreCase)
        {
            "AND","OR","NOT","XOR","MOD","ANDALSO","ORELSE","IS","LIKE"
        };

        private static readonly Regex RegexHex = new(@"^&[Hh][0-9A-Fa-f]+[%&@!#$]?$", RegexOptions.Compiled);
        private static readonly Regex RegexOct = new(@"^&[Oo][0-7]+[%&@!#$]?$", RegexOptions.Compiled);
        private static readonly Regex RegexDec = new(@"^\d+[%&@!#$]?$", RegexOptions.Compiled);
        private static readonly Regex RegexFloat1 = new(@"^\d+\.\d+([EeDd][+-]?\d+)?[%&@!#$]?$", RegexOptions.Compiled);
        private static readonly Regex RegexFloat2 = new(@"^\d+[EeDd][+-]?\d+[%&@!#$]?$", RegexOptions.Compiled);
        private static readonly Regex RegexIdent = new(@"^[A-Za-z_][A-Za-z0-9_]*[%&@!#$]?$", RegexOptions.Compiled);

        public LexerService(IFileReader fileReader)
        {
            _fileReader = fileReader ?? throw new ArgumentNullException(nameof(fileReader));
        }

        public List<Token> AnalyzeFile(string filePath)
        {
            if (!_fileReader.Exists(filePath))
            {
                throw new FileNotFoundException("Файл з кодом не знайдено", filePath);
            }
            return AnalyzeSource(_fileReader.ReadText(filePath));
        }

        public List<Token> AnalyzeSource(string src)
        {
            return SplitLexemes(src).Select(Classify).ToList();
        }

        // Чистий основний цикл
        public List<Frag> SplitLexemes(string src)
        {
            var outList = new List<Frag>();
            int i = 0, line = 1, col = 1;

            while (i < src.Length)
            {
                char c = src[i];
                if (char.IsWhiteSpace(c))
                {
                    Advance(ref i, ref line, ref col, c);
                    continue;
                }

                if (!TryExtractSpecificToken(src, ref i, ref line, ref col, outList))
                {
                    outList.Add(new Frag(c.ToString(), line, col));
                    Advance(ref i, ref line, ref col, c);
                }
            }
            return outList;
        }

        // Винесений диспетчер токенів
        private bool TryExtractSpecificToken(string src, ref int i, ref int line, ref int col, List<Frag> outList)
        {
            if (TryReadSingleLineToken(src, ref i, ref line, ref col, '\'', out var f1)) { outList.Add(f1); return true; }
            if (TryReadSingleLineToken(src, ref i, ref line, ref col, '#', out var f2)) { outList.Add(f2); return true; }
            if (TryReadStringLiteral(src, ref i, ref line, ref col, out var f3)) { outList.Add(f3); return true; }
            if (TryReadHexOctal(src, ref i, ref line, ref col, out var f4)) { outList.Add(f4); return true; }
            if (TryReadNumber(src, ref i, ref line, ref col, out var f5)) { outList.Add(f5); return true; }
            if (TryReadIdentifier(src, ref i, ref line, ref col, out var f6)) { outList.Add(f6); return true; }
            if (TryReadOperator(src, ref i, ref line, ref col, out var f7)) { outList.Add(f7); return true; }
            return false;
        }

        private void Advance(ref int index, ref int line, ref int col, char c)
        {
            if (c == '\n') { line++; col = 1; } else { col++; }
            index++;
        }

        private bool IsTypeSuffix(char c) => "%&@!#$".Contains(c);
        private bool IsHex(char c) => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
        private bool IsOct(char c) => c >= '0' && c <= '7';
        private bool IsDecimalPoint(string src, int i) => i + 1 < src.Length && src[i] == '.' && char.IsDigit(src[i + 1]);
        private bool IsExponent(string src, int i) => i < src.Length && (src[i] == 'E' || src[i] == 'e' || src[i] == 'D' || src[i] == 'd');
        private bool IsSign(string src, int i) => i < src.Length && (src[i] == '+' || src[i] == '-');
        private bool IsValidHexOctTail(char c) => !char.IsWhiteSpace(c) && !kOneCharOps.Contains(c) && !kDelims.Contains(c);

        private void ConsumeDigits(string src, ref int i, ref int line, ref int col, ref string lex)
        {
            while (i < src.Length && char.IsDigit(src[i])) { lex += src[i]; Advance(ref i, ref line, ref col, src[i]); }
        }

        private void ConsumeTypeSuffix(string src, ref int i, ref int line, ref int col, ref string lex)
        {
            while (i < src.Length && IsTypeSuffix(src[i])) { lex += src[i]; Advance(ref i, ref line, ref col, src[i]); }
        }

        private bool TryReadSingleLineToken(string src, ref int i, ref int line, ref int col, char startChar, out Frag frag)
        {
            frag = null;
            if (src[i] != startChar) return false;

            int sl = line, sc = col;
            string lex = "";
            while (i < src.Length && src[i] != '\n' && src[i] != '\r')
            {
                lex += src[i];
                Advance(ref i, ref line, ref col, src[i]);
            }
            frag = new Frag(lex, sl, sc);
            return true;
        }

        private bool TryReadStringLiteral(string src, ref int i, ref int line, ref int col, out Frag frag)
        {
            frag = null;
            if (src[i] != '"') return false;

            int sl = line, sc = col;
            string lex = src[i].ToString();
            Advance(ref i, ref line, ref col, src[i]);

            while (i < src.Length)
            {
                char d = src[i];
                lex += d;
                Advance(ref i, ref line, ref col, d);
                if (d == '"' || d == '\n') break;
            }
            frag = new Frag(lex, sl, sc);
            return true;
        }

        private bool TryReadHexOctal(string src, ref int i, ref int line, ref int col, out Frag frag)
        {
            frag = null;
            if (src[i] != '&') return false;

            char next = (i + 1 < src.Length) ? src[i + 1] : '\0';
            if (next != 'H' && next != 'h' && next != 'O' && next != 'o') return false;

            int sl = line, sc = col;
            string lex = src[i].ToString() + next.ToString();
            Advance(ref i, ref line, ref col, src[i]);
            Advance(ref i, ref line, ref col, src[i]);

            if (lex[1] == 'H' || lex[1] == 'h')
            {
                while (i < src.Length && IsHex(src[i])) { lex += src[i]; Advance(ref i, ref line, ref col, src[i]); }
            }
            else
            {
                while (i < src.Length && IsOct(src[i])) { lex += src[i]; Advance(ref i, ref line, ref col, src[i]); }
            }

            ConsumeTypeSuffix(src, ref i, ref line, ref col, ref lex);

            while (i < src.Length && IsValidHexOctTail(src[i]))
            {
                lex += src[i]; Advance(ref i, ref line, ref col, src[i]);
            }

            frag = new Frag(lex, sl, sc);
            return true;
        }

        private bool TryReadNumber(string src, ref int i, ref int line, ref int col, out Frag frag)
        {
            frag = null;
            if (!char.IsDigit(src[i])) return false;

            int sl = line, sc = col;
            string lex = "";

            ConsumeDigits(src, ref i, ref line, ref col, ref lex);

            if (IsDecimalPoint(src, i))
            {
                lex += src[i]; Advance(ref i, ref line, ref col, src[i]);
                ConsumeDigits(src, ref i, ref line, ref col, ref lex);
            }

            if (IsExponent(src, i))
            {
                lex += src[i]; Advance(ref i, ref line, ref col, src[i]);
                if (IsSign(src, i))
                {
                    lex += src[i]; Advance(ref i, ref line, ref col, src[i]);
                }
                ConsumeDigits(src, ref i, ref line, ref col, ref lex);
            }

            ConsumeTypeSuffix(src, ref i, ref line, ref col, ref lex);

            frag = new Frag(lex, sl, sc);
            return true;
        }

        private bool TryReadIdentifier(string src, ref int i, ref int line, ref int col, out Frag frag)
        {
            frag = null;
            if (!char.IsLetter(src[i]) && src[i] != '_') return false;

            int sl = line, sc = col;
            string lex = "";
            while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] == '_'))
            {
                lex += src[i];
                Advance(ref i, ref line, ref col, src[i]);
            }

            ConsumeTypeSuffix(src, ref i, ref line, ref col, ref lex);

            frag = new Frag(lex, sl, sc);
            return true;
        }

        private bool TryReadOperator(string src, ref int i, ref int line, ref int col, out Frag frag)
        {
            frag = null;
            foreach (var op in kTwoCharOps)
            {
                if (i + 1 < src.Length && src[i] == op[0] && src[i + 1] == op[1])
                {
                    int sl = line, sc = col;
                    Advance(ref i, ref line, ref col, src[i]);
                    Advance(ref i, ref line, ref col, src[i]);
                    frag = new Frag(op, sl, sc);
                    return true;
                }
            }
            return false;
        }

        // Головний метод
        public Token Classify(Frag f)
        {
            if (TryClassifyLiteral(f, out var t1)) return t1;
            if (TryClassifyNumber(f, out var t2)) return t2;
            if (TryClassifyOperatorOrDelim(f, out var t3)) return t3;
            if (TryClassifyKeywordOrIdent(f, out var t4)) return t4;

            return new Token(TokenType.ERROR, f.Lex, f.Line, f.Col);
        }

        // Дрібні методи-помічники для класифікації

        private bool TryClassifyLiteral(Frag f, out Token token)
        {
            token = null;
            string s = f.Lex;

            if (s.StartsWith("'")) { token = new Token(TokenType.COMMENT, s, f.Line, f.Col); return true; }
            if (s.StartsWith("#")) { token = new Token(TokenType.PREPROCESSOR, s, f.Line, f.Col); return true; }

            if (s.StartsWith("\"") && s.EndsWith("\"") && s.Length >= 2)
            {
                var type = s.Length == 3 ? TokenType.CHAR : TokenType.STRING;
                token = new Token(type, s, f.Line, f.Col);
                return true;
            }
            return false;
        }

        private bool TryClassifyNumber(Frag f, out Token token)
        {
            token = null;
            string s = f.Lex;

            if (RegexHex.IsMatch(s)) { token = new Token(TokenType.NUMBER_HEX, s, f.Line, f.Col); return true; }
            if (RegexOct.IsMatch(s)) { token = new Token(TokenType.NUMBER_OCT, s, f.Line, f.Col); return true; }

            if (s.StartsWith("&H", StringComparison.OrdinalIgnoreCase) || s.StartsWith("&O", StringComparison.OrdinalIgnoreCase))
            {
                token = new Token(TokenType.ERROR, s, f.Line, f.Col); return true;
            }

            if (RegexDec.IsMatch(s)) { token = new Token(TokenType.NUMBER_DEC, s, f.Line, f.Col); return true; }
            if (RegexFloat1.IsMatch(s)) { token = new Token(TokenType.NUMBER_FLOAT, s, f.Line, f.Col); return true; }
            if (RegexFloat2.IsMatch(s)) { token = new Token(TokenType.NUMBER_FLOAT, s, f.Line, f.Col); return true; }

            return false;
        }

        private bool TryClassifyOperatorOrDelim(Frag f, out Token token)
        {
            token = null;
            string s = f.Lex;
            string u = s.ToUpperInvariant();

            if (kTwoCharOps.Contains(s)) { token = new Token(TokenType.OPERATOR, s, f.Line, f.Col); return true; }
            if (s.Length == 1 && kOneCharOps.Contains(s[0])) { token = new Token(TokenType.OPERATOR, s, f.Line, f.Col); return true; }
            if (s.Length == 1 && kDelims.Contains(s[0])) { token = new Token(TokenType.DELIM, s, f.Line, f.Col); return true; }
            if (kWordOperators.Contains(u)) { token = new Token(TokenType.OPERATOR, s, f.Line, f.Col); return true; }

            return false;
        }

        private bool TryClassifyKeywordOrIdent(Frag f, out Token token)
        {
            token = null;
            string s = f.Lex;
            string u = s.ToUpperInvariant();

            if (kKeywords.Contains(u)) { token = new Token(TokenType.KEYWORD, s, f.Line, f.Col); return true; }
            if (RegexIdent.IsMatch(s)) { token = new Token(TokenType.IDENT, s, f.Line, f.Col); return true; }

            return false;
        }
    }
}