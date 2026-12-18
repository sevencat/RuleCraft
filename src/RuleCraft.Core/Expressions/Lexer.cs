using System.Globalization;

namespace RuleCraft.Core;

internal enum TokenKind
{
    Number,
    String,
    Identifier,
    Plus,
    Minus,
    Star,
    Slash,
    Percent,
    EqualEqual,
    BangEqual,
    Greater,
    GreaterEqual,
    Less,
    LessEqual,
    AndAnd,
    OrOr,
    Bang,
    Question,
    Colon,
    Dot,
    Comma,
    LeftParen,
    RightParen,
    LeftBracket,
    RightBracket,
    End,
}

internal readonly record struct Token(TokenKind Kind, string Text, object? Value, int Position);

internal static class ExpressionLexer
{
    public static List<Token> Tokenize(string source)
    {
        var tokens = new List<Token>();
        var i = 0;

        while (i < source.Length)
        {
            var ch = source[i];
            if (char.IsWhiteSpace(ch))
            {
                i++;
                continue;
            }

            var start = i;

            if (char.IsDigit(ch))
            {
                tokens.Add(ReadNumber(source, ref i));
                continue;
            }

            if (ch == '"')
            {
                tokens.Add(ReadString(source, ref i));
                continue;
            }

            if (ch == '_' || char.IsLetter(ch))
            {
                i++;
                while (i < source.Length && (source[i] == '_' || char.IsLetterOrDigit(source[i])))
                {
                    i++;
                }

                var text = source[start..i];
                tokens.Add(new Token(TokenKind.Identifier, text, null, start));
                continue;
            }

            switch (ch)
            {
                case '+':
                    tokens.Add(new Token(TokenKind.Plus, "+", null, start));
                    i++;
                    break;
                case '-':
                    tokens.Add(new Token(TokenKind.Minus, "-", null, start));
                    i++;
                    break;
                case '*':
                    tokens.Add(new Token(TokenKind.Star, "*", null, start));
                    i++;
                    break;
                case '/':
                    tokens.Add(new Token(TokenKind.Slash, "/", null, start));
                    i++;
                    break;
                case '%':
                    tokens.Add(new Token(TokenKind.Percent, "%", null, start));
                    i++;
                    break;
                case '?':
                    tokens.Add(new Token(TokenKind.Question, "?", null, start));
                    i++;
                    break;
                case ':':
                    tokens.Add(new Token(TokenKind.Colon, ":", null, start));
                    i++;
                    break;
                case '.':
                    tokens.Add(new Token(TokenKind.Dot, ".", null, start));
                    i++;
                    break;
                case ',':
                    tokens.Add(new Token(TokenKind.Comma, ",", null, start));
                    i++;
                    break;
                case '(':
                    tokens.Add(new Token(TokenKind.LeftParen, "(", null, start));
                    i++;
                    break;
                case ')':
                    tokens.Add(new Token(TokenKind.RightParen, ")", null, start));
                    i++;
                    break;
                case '[':
                    tokens.Add(new Token(TokenKind.LeftBracket, "[", null, start));
                    i++;
                    break;
                case ']':
                    tokens.Add(new Token(TokenKind.RightBracket, "]", null, start));
                    i++;
                    break;
                case '=':
                    if (i + 1 < source.Length && source[i + 1] == '=')
                    {
                        tokens.Add(new Token(TokenKind.EqualEqual, "==", null, start));
                        i += 2;
                    }
                    else
                    {
                        throw new ExpressionSyntaxException("意外的字符 '='，相等比较请使用 '=='", start);
                    }

                    break;
                case '!':
                    if (i + 1 < source.Length && source[i + 1] == '=')
                    {
                        tokens.Add(new Token(TokenKind.BangEqual, "!=", null, start));
                        i += 2;
                    }
                    else
                    {
                        tokens.Add(new Token(TokenKind.Bang, "!", null, start));
                        i++;
                    }

                    break;
                case '>':
                    if (i + 1 < source.Length && source[i + 1] == '=')
                    {
                        tokens.Add(new Token(TokenKind.GreaterEqual, ">=", null, start));
                        i += 2;
                    }
                    else
                    {
                        tokens.Add(new Token(TokenKind.Greater, ">", null, start));
                        i++;
                    }

                    break;
                case '<':
                    if (i + 1 < source.Length && source[i + 1] == '=')
                    {
                        tokens.Add(new Token(TokenKind.LessEqual, "<=", null, start));
                        i += 2;
                    }
                    else
                    {
                        tokens.Add(new Token(TokenKind.Less, "<", null, start));
                        i++;
                    }

                    break;
                case '&':
                    if (i + 1 < source.Length && source[i + 1] == '&')
                    {
                        tokens.Add(new Token(TokenKind.AndAnd, "&&", null, start));
                        i += 2;
                    }
                    else
                    {
                        throw new ExpressionSyntaxException("意外的字符 '&'，逻辑与请使用 '&&'", start);
                    }

                    break;
                case '|':
                    if (i + 1 < source.Length && source[i + 1] == '|')
                    {
                        tokens.Add(new Token(TokenKind.OrOr, "||", null, start));
                        i += 2;
                    }
                    else
                    {
                        throw new ExpressionSyntaxException("意外的字符 '|'，逻辑或请使用 '||'", start);
                    }

                    break;
                default:
                    throw new ExpressionSyntaxException($"不支持的字符 '{ch}'", start);
            }
        }

        tokens.Add(new Token(TokenKind.End, string.Empty, null, source.Length));
        return tokens;
    }

    private static Token ReadNumber(string source, ref int i)
    {
        var start = i;
        while (i < source.Length && char.IsDigit(source[i]))
        {
            i++;
        }

        if (i < source.Length && source[i] == '.' && i + 1 < source.Length && char.IsDigit(source[i + 1]))
        {
            i++;
            while (i < source.Length && char.IsDigit(source[i]))
            {
                i++;
            }
        }

        var numberText = source[start..i];
        if (i < source.Length && (source[i] == 'm' || source[i] == 'M'))
        {
            i++;
        }

        if (!decimal.TryParse(numberText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            throw new ExpressionSyntaxException($"无效的数字字面量 '{numberText}'", start);
        }

        return new Token(TokenKind.Number, source[start..i], value, start);
    }

    private static Token ReadString(string source, ref int i)
    {
        var start = i;
        i++; // skip opening quote
        var builder = new System.Text.StringBuilder();

        while (i < source.Length)
        {
            var ch = source[i];
            if (ch == '"')
            {
                i++;
                return new Token(TokenKind.String, source[start..i], builder.ToString(), start);
            }

            if (ch == '\\')
            {
                i++;
                if (i >= source.Length)
                {
                    break;
                }

                var escaped = source[i];
                switch (escaped)
                {
                    case '"':
                        builder.Append('"');
                        i++;
                        break;
                    case '\\':
                        builder.Append('\\');
                        i++;
                        break;
                    case 'n':
                        builder.Append('\n');
                        i++;
                        break;
                    case 'r':
                        builder.Append('\r');
                        i++;
                        break;
                    case 't':
                        builder.Append('\t');
                        i++;
                        break;
                    case 'u':
                        if (i + 4 < source.Length &&
                            int.TryParse(source.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                        {
                            builder.Append((char)code);
                            i += 5;
                        }
                        else
                        {
                            throw new ExpressionSyntaxException("无效的 Unicode 转义序列", start);
                        }

                        break;
                    default:
                        throw new ExpressionSyntaxException($"不支持的转义字符 '\\{escaped}'", i - 1);
                }

                continue;
            }

            builder.Append(ch);
            i++;
        }

        throw new ExpressionSyntaxException("字符串字面量未闭合", start);
    }
}
