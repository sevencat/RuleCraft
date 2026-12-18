namespace RuleCraft.Core;

internal sealed class ExpressionParser
{
    private readonly List<Token> _tokens;
    private int _index;

    private ExpressionParser(List<Token> tokens)
    {
        _tokens = tokens;
    }

    public static Expr Parse(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ExpressionSyntaxException("表达式不能为空", 0);
        }

        var parser = new ExpressionParser(ExpressionLexer.Tokenize(source));
        var expr = parser.ParseConditional();
        if (parser.Current.Kind != TokenKind.End)
        {
            throw new ExpressionSyntaxException($"意外的符号 '{parser.Current.Text}'", parser.Current.Position);
        }

        return expr;
    }

    private Token Current => _tokens[_index];

    private Token Advance() => _tokens[_index++];

    private bool Match(TokenKind kind)
    {
        if (Current.Kind == kind)
        {
            _index++;
            return true;
        }

        return false;
    }

    private Token Expect(TokenKind kind, string message)
    {
        if (Current.Kind != kind)
        {
            throw new ExpressionSyntaxException(message, Current.Position);
        }

        return Advance();
    }

    private Expr ParseConditional()
    {
        var condition = ParseOr();
        if (Match(TokenKind.Question))
        {
            var whenTrue = ParseConditional();
            Expect(TokenKind.Colon, "三目表达式缺少 ':'");
            var whenFalse = ParseConditional();
            return new ConditionalExpr(condition, whenTrue, whenFalse);
        }

        return condition;
    }

    private Expr ParseOr()
    {
        var left = ParseAnd();
        while (Match(TokenKind.OrOr))
        {
            var right = ParseAnd();
            left = new BinaryExpr("||", left, right);
        }

        return left;
    }

    private Expr ParseAnd()
    {
        var left = ParseEquality();
        while (Match(TokenKind.AndAnd))
        {
            var right = ParseEquality();
            left = new BinaryExpr("&&", left, right);
        }

        return left;
    }

    private Expr ParseEquality()
    {
        var left = ParseComparison();
        while (true)
        {
            if (Match(TokenKind.EqualEqual))
            {
                left = new BinaryExpr("==", left, ParseComparison());
            }
            else if (Match(TokenKind.BangEqual))
            {
                left = new BinaryExpr("!=", left, ParseComparison());
            }
            else
            {
                return left;
            }
        }
    }

    private Expr ParseComparison()
    {
        var left = ParseAdditive();
        while (true)
        {
            if (Match(TokenKind.Greater))
            {
                left = new BinaryExpr(">", left, ParseAdditive());
            }
            else if (Match(TokenKind.GreaterEqual))
            {
                left = new BinaryExpr(">=", left, ParseAdditive());
            }
            else if (Match(TokenKind.Less))
            {
                left = new BinaryExpr("<", left, ParseAdditive());
            }
            else if (Match(TokenKind.LessEqual))
            {
                left = new BinaryExpr("<=", left, ParseAdditive());
            }
            else
            {
                return left;
            }
        }
    }

    private Expr ParseAdditive()
    {
        var left = ParseMultiplicative();
        while (true)
        {
            if (Match(TokenKind.Plus))
            {
                left = new BinaryExpr("+", left, ParseMultiplicative());
            }
            else if (Match(TokenKind.Minus))
            {
                left = new BinaryExpr("-", left, ParseMultiplicative());
            }
            else
            {
                return left;
            }
        }
    }

    private Expr ParseMultiplicative()
    {
        var left = ParseUnary();
        while (true)
        {
            if (Match(TokenKind.Star))
            {
                left = new BinaryExpr("*", left, ParseUnary());
            }
            else if (Match(TokenKind.Slash))
            {
                left = new BinaryExpr("/", left, ParseUnary());
            }
            else if (Match(TokenKind.Percent))
            {
                left = new BinaryExpr("%", left, ParseUnary());
            }
            else
            {
                return left;
            }
        }
    }

    private Expr ParseUnary()
    {
        if (Match(TokenKind.Bang))
        {
            return new UnaryExpr("!", ParseUnary());
        }

        if (Match(TokenKind.Minus))
        {
            return new UnaryExpr("-", ParseUnary());
        }

        return ParsePostfix();
    }

    private Expr ParsePostfix()
    {
        var expr = ParsePrimary();
        while (true)
        {
            if (Match(TokenKind.Dot))
            {
                var member = Expect(TokenKind.Identifier, "'.' 后应为字段名");
                expr = new MemberExpr(expr, member.Text);
            }
            else if (Match(TokenKind.LeftBracket))
            {
                var index = ParseConditional();
                Expect(TokenKind.RightBracket, "下标访问缺少 ']'");
                expr = new IndexExpr(expr, index);
            }
            else if (Match(TokenKind.LeftParen))
            {
                var args = new List<Expr>();
                if (Current.Kind != TokenKind.RightParen)
                {
                    args.Add(ParseConditional());
                    while (Match(TokenKind.Comma))
                    {
                        args.Add(ParseConditional());
                    }
                }

                Expect(TokenKind.RightParen, "函数调用缺少 ')'");
                expr = new CallExpr(expr, args);
            }
            else
            {
                return expr;
            }
        }
    }

    private Expr ParsePrimary()
    {
        var token = Current;
        switch (token.Kind)
        {
            case TokenKind.Number:
                Advance();
                return new LiteralExpr(token.Value);
            case TokenKind.String:
                Advance();
                return new LiteralExpr(token.Value);
            case TokenKind.Identifier:
                Advance();
                switch (token.Text)
                {
                    case "true":
                        return new LiteralExpr(true);
                    case "false":
                        return new LiteralExpr(false);
                    case "null":
                        return new LiteralExpr(null);
                    default:
                        return new NameExpr(token.Text);
                }
            case TokenKind.LeftParen:
                Advance();
                var inner = ParseConditional();
                Expect(TokenKind.RightParen, "括号未闭合，缺少 ')'");
                return inner;
            default:
                throw new ExpressionSyntaxException($"意外的符号 '{token.Text}'", token.Position);
        }
    }
}
