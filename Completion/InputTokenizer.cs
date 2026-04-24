namespace SpectreDraft.Completion;

public enum TokenKind { Command, ParameterName, ParameterValue }

public readonly record struct Token(string Text, int Start, int End, TokenKind Kind);

public static class InputTokenizer
{
    /// <summary>
    /// Tokenize the input and identify which token (if any) the caret sits inside/at the end of.
    /// Handles simple quoting and `--parameter=value` pairs (split into ParameterName + ParameterValue tokens).
    /// </summary>
    public static (List<Token> Tokens, int CurrentIndex) Tokenize(string line, int caret)
    {
        var tokens = new List<Token>();
        int i = 0;
        int n = line.Length;
        bool hasParameter = false;

        while (i < n)
        {
            // skip whitespace
            while (i < n && char.IsWhiteSpace(line[i])) i++;
            if (i >= n) break;

            int start = i;
            char q = '\0';
            if (line[i] == '"' || line[i] == '\'')
            {
                q = line[i];
                i++;
                int vs = i;
                while (i < n && line[i] != q) i++;
                var text = line.Substring(vs, i - vs);
                if (i < n) i++; // consume closing quote
                tokens.Add(new Token(text, start, i, TokenKind.ParameterValue));
                continue;
            }

            while (i < n && !char.IsWhiteSpace(line[i])) i++;
            var raw = line.Substring(start, i - start);

            if (raw.StartsWith("-"))
            {
                hasParameter = true;
                int eq = raw.IndexOf('=');
                if (eq >= 0)
                {
                    var parameter = raw.Substring(0, eq);
                    var val  = raw.Substring(eq + 1);
                    tokens.Add(new Token(parameter, start, start + eq, TokenKind.ParameterName));
                    tokens.Add(new Token(val,  start + eq + 1, i, TokenKind.ParameterValue));
                }
                else
                {
                    tokens.Add(new Token(raw, start, i, TokenKind.ParameterName));
                }
            }
            else
            {
                if (hasParameter)
                {
                    tokens.Add(new Token(raw, start, i, TokenKind.ParameterValue));
                }
                else
                {
                    tokens.Add(new Token(raw, start, i, TokenKind.Command));
                }
            }
        }

        // find token at caret (caret sits at end of a token we're editing)
        int currentIndex = -1;
        for (int t = 0; t < tokens.Count; t++)
        {
            var tok = tokens[t];
            if (caret >= tok.Start && caret <= tok.End)
            {
                currentIndex = t;
                break;
            }
        }

        return (tokens, currentIndex);
    }
}

