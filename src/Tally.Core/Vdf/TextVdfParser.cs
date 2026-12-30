using System.Text;

namespace Tally.Core.Vdf;

/// <summary>
/// Represents a section or key/value pair in Valve's text KeyValues (VDF / ACF) format.
/// </summary>
public sealed class TextVdfNode
{
    public TextVdfNode(string name, string? value = null, bool isSection = false)
    {
        Name = name;
        Value = value;
        IsSection = isSection;
    }

    public string Name { get; }
    public string? Value { get; }
    public bool IsSection { get; }
    public List<TextVdfNode> Children { get; } = [];

    public TextVdfNode? this[string name] => GetChild(name);

    public TextVdfNode? GetChild(string name)
    {
        for (int i = 0; i < Children.Count; i++)
        {
            if (string.Equals(Children[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return Children[i];
            }
        }
        return null;
    }

    public IEnumerable<TextVdfNode> GetChildren(string name)
    {
        foreach (var child in Children)
        {
            if (string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                yield return child;
            }
        }
    }

    public TextVdfNode? FindByPath(params string[] path)
    {
        TextVdfNode? current = this;
        foreach (string segment in path)
        {
            current = current?.GetChild(segment);
            if (current is null)
            {
                return null;
            }
        }
        return current;
    }
}

/// <summary>
/// Streaming recursive-descent parser for Valve text VDF/ACF files (libraryfolders.vdf, appmanifest_*.acf, localconfig.vdf).
/// </summary>
public static class TextVdfParser
{
    public const int MaxNestingDepth = 64;

    private enum TokenKind
    {
        String,
        OpenBrace,
        CloseBrace,
        EndOfInput,
    }

    private readonly record struct Token(TokenKind Kind, string Text, int Line, int Column);

    public static TextVdfNode ParseFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Parse(reader.ReadToEnd());
    }

    public static TextVdfNode Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var tokenizer = new Tokenizer(content);
        var root = new TextVdfNode("root", isSection: true);
        ParseSection(ref tokenizer, root, depth: 0, expectClosingBrace: false);
        return root;
    }

    private static void ParseSection(ref Tokenizer tokenizer, TextVdfNode parent, int depth, bool expectClosingBrace)
    {
        if (depth > MaxNestingDepth)
        {
            throw new FormatException($"Text VDF exceeded maximum nesting depth of {MaxNestingDepth}.");
        }

        while (true)
        {
            Token token = tokenizer.NextToken();

            if (token.Kind == TokenKind.EndOfInput)
            {
                if (expectClosingBrace)
                {
                    throw new FormatException($"Unexpected end of VDF input while expecting '}}' (opened near depth {depth}).");
                }
                return;
            }

            if (token.Kind == TokenKind.CloseBrace)
            {
                if (!expectClosingBrace)
                {
                    throw new FormatException($"Unexpected '}}' at line {token.Line}, column {token.Column}.");
                }
                return;
            }

            if (token.Kind != TokenKind.String)
            {
                throw new FormatException($"Unexpected '{{' at line {token.Line}, column {token.Column}; expected key name.");
            }

            string key = token.Text;
            Token next = tokenizer.NextToken();

            if (next.Kind == TokenKind.OpenBrace)
            {
                var childSection = new TextVdfNode(key, isSection: true);
                ParseSection(ref tokenizer, childSection, depth + 1, expectClosingBrace: true);
                parent.Children.Add(childSection);
            }
            else if (next.Kind == TokenKind.String)
            {
                parent.Children.Add(new TextVdfNode(key, next.Text, isSection: false));
            }
            else
            {
                throw new FormatException($"Expected value or '{{' for key '{key}' at line {next.Line}, column {next.Column}.");
            }
        }
    }

    private ref struct Tokenizer
    {
        private readonly string _text;
        private int _index;
        private int _line;
        private int _column;

        public Tokenizer(string text)
        {
            _text = text;
            _index = 0;
            _line = 1;
            _column = 1;

            if (_text.Length > 0 && _text[0] == '\uFEFF')
            {
                _index = 1;
            }
        }

        public Token NextToken()
        {
            SkipWhitespaceAndComments();

            if (_index >= _text.Length)
            {
                return new Token(TokenKind.EndOfInput, string.Empty, _line, _column);
            }

            int startLine = _line;
            int startCol = _column;
            char ch = _text[_index];

            if (ch == '{')
            {
                Advance();
                return new Token(TokenKind.OpenBrace, "{", startLine, startCol);
            }

            if (ch == '}')
            {
                Advance();
                return new Token(TokenKind.CloseBrace, "}", startLine, startCol);
            }

            if (ch == '"')
            {
                return new Token(TokenKind.String, ReadQuotedString(startLine, startCol), startLine, startCol);
            }

            return new Token(TokenKind.String, ReadUnquotedString(), startLine, startCol);
        }

        private void SkipWhitespaceAndComments()
        {
            while (_index < _text.Length)
            {
                char ch = _text[_index];
                if (char.IsWhiteSpace(ch))
                {
                    Advance();
                    continue;
                }

                if (ch == '/' && _index + 1 < _text.Length && _text[_index + 1] == '/')
                {
                    while (_index < _text.Length && _text[_index] != '\n')
                    {
                        Advance();
                    }
                    continue;
                }

                break;
            }
        }

        private string ReadQuotedString(int startLine, int startCol)
        {
            Advance(); // consume opening quote
            int contentStart = _index;
            StringBuilder? sb = null;

            while (_index < _text.Length)
            {
                char ch = _text[_index];
                if (ch == '"')
                {
                    int contentEnd = _index;
                    Advance();
                    return sb is not null ? sb.ToString() : _text[contentStart..contentEnd];
                }

                if (ch == '\\')
                {
                    sb ??= new StringBuilder(Math.Max(32, (_index - contentStart) + 32));
                    if (sb.Length == 0 && _index > contentStart)
                    {
                        sb.Append(_text, contentStart, _index - contentStart);
                    }

                    Advance();
                    if (_index >= _text.Length)
                    {
                        break;
                    }

                    char esc = _text[_index];
                    Advance();
                    switch (esc)
                    {
                        case '"':
                            sb.Append('"');
                            break;
                        case '\\':
                            sb.Append('\\');
                            break;
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        default:
                            sb.Append('\\');
                            sb.Append(esc);
                            break;
                    }
                    continue;
                }

                sb?.Append(ch);
                Advance();
            }

            throw new FormatException($"Unterminated quoted string starting at line {startLine}, column {startCol}.");
        }

        private string ReadUnquotedString()
        {
            int start = _index;
            while (_index < _text.Length)
            {
                char ch = _text[_index];
                if (char.IsWhiteSpace(ch) || ch == '{' || ch == '}' || ch == '"')
                {
                    break;
                }
                Advance();
            }
            return _text[start.._index];
        }

        private void Advance()
        {
            if (_index < _text.Length)
            {
                if (_text[_index] == '\n')
                {
                    _line++;
                    _column = 1;
                }
                else
                {
                    _column++;
                }
                _index++;
            }
        }
    }
}
