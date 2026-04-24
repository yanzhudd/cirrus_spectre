namespace SpectreDraft.Completion;

public enum SuggestionKind
{
    Command,
    ParameterName,
    ParameterValue
}

public readonly record struct Suggestion(
    string Display,
    string InsertText,
    string? Description,
    SuggestionKind Kind);

public sealed class AzCompleter
{
    private readonly AzNode _root;

    public AzCompleter(AzNode root) => _root = root;

    public (IReadOnlyList<Suggestion> Items, int ReplaceStart, int ReplaceEnd) GetSuggestions(string line, int caret)
    {
        var (tokens, currentIdx) = InputTokenizer.Tokenize(line, caret);

        // Figure out the prefix we're completing and its replacement span.
        string prefix;
        int replaceStart, replaceEnd;
        Token? current = currentIdx >= 0 ? tokens[currentIdx] : null;

        if (current is { } cur && caret > cur.Start)
        {
            // caret inside/at end of a token; we treat it as editing the token up to caret
            prefix = line.Substring(cur.Start, caret - cur.Start);
            replaceStart = cur.Start;
            replaceEnd = cur.End;
        }
        else
        {
            // caret in whitespace: inserting a new token
            prefix = "";
            replaceStart = caret;
            replaceEnd = caret;
        }

        // If we stripped a leading '-' parameter being edited, treat it as parameter prefix
        bool editingParameterName = prefix.StartsWith("-");

        // Resolve the node we're inside by walking positional words before the current token.
        var positional = new List<string>();
        int upto = currentIdx >= 0 ? currentIdx : tokens.Count;
        for (int i = 0; i < upto; i++)
        {
            var t = tokens[i];
            if (t.Kind == TokenKind.Command) positional.Add(t.Text);
            // Parameters + their values are skipped for node navigation.
            else if (t.Kind == TokenKind.ParameterName)
            {
                // if next token is value, skip it too
                var param = FindParamOnPath(positional, t.Text);
                if (param is { TakesValue: true } && i + 1 < upto && tokens[i + 1].Kind == TokenKind.ParameterValue)
                    i++;
            }
        }

        // Leading "azv2" is optional; swallow it if the user typed it.
        if (positional.Count > 0 && positional[0].Equals("azv2", StringComparison.OrdinalIgnoreCase))
            positional.RemoveAt(0);

        var node = _root;
        foreach (var p in positional)
        {
            var next = node.FindChild(p);
            if (next is null) break;
            node = next;
        }

        if (!editingParameterName && currentIdx > 0)
        {
            var prev = tokens[currentIdx - 1];
            // Are we completing a value for the previous parameter?
            if (prev.Kind == TokenKind.ParameterName)
            {
                var param = FindParamOnNode(node, prev.Text) ?? FindGlobal(prev.Text);
                if (param is { TakesValue: true })
                {
                    return (ValueSuggestions(param, prefix), replaceStart, replaceEnd);
                }
            }
        }

        // Also: caret in whitespace right after a parameter that takes a value
        if (!editingParameterName && current is null && tokens.Count > 0)
        {
            var last = tokens[^1];
            if (last.Kind == TokenKind.ParameterName && last.End <= caret)
            {
                var param = FindParamOnNode(node, last.Text) ?? FindGlobal(last.Text);
                if (param is { TakesValue: true })
                    return (ValueSuggestions(param, prefix), replaceStart, replaceEnd);
            }
        }

        if (editingParameterName)
        {
            return (ParameterNameSuggestions(node, prefix), replaceStart, replaceEnd);
        }

        // Otherwise: complete a subcommand or parameters of the current node.
        var commandSuggestions = CommandSuggestions(node, prefix);
        var parameterNameSuggestions = ParameterNameSuggestions(node, prefix);
        return (commandSuggestions.Concat(parameterNameSuggestions).ToList(), replaceStart, replaceEnd);
    }

    private static IReadOnlyList<Suggestion> CommandSuggestions(AzNode node, string prefix) =>
        node.Children
            .Where(c => c.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Name)
            .Select(c => new Suggestion(c.Name, c.Name, c.Summary, SuggestionKind.Command))
            .ToList();

    private IReadOnlyList<Suggestion> ParameterNameSuggestions(AzNode node, string prefix)
    {
        var results = new List<Suggestion>();
        foreach (var p in node.Parameters)
            AddParameterName(results, p, prefix);
        foreach (var p in _root.GlobalParameters)
            AddParameterName(results, p, prefix);
        return results
            .GroupBy(s => s.InsertText)
            .Select(g => g.First())
            .OrderBy(s => s.InsertText)
            .ToList();
    }

    private static void AddParameterName(List<Suggestion> results, AzParameter p, string prefix)
    {
        foreach (var name in p.AllNames())
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                results.Add(new Suggestion(name, name, p.Summary, SuggestionKind.ParameterName));
        }
    }

    private static IReadOnlyList<Suggestion> ValueSuggestions(AzParameter param, string prefix)
    {
        if (param.ValueChoices is null) return Array.Empty<Suggestion>();
        return param.ValueChoices
            .Where(v => v.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(v => new Suggestion(v, v, null, SuggestionKind.ParameterValue))
            .ToList();
    }

    private AzParameter? FindParamOnNode(AzNode node, string parameterName) =>
        node.Parameters.FirstOrDefault(p => p.AllNames().Any(n => n.Equals(parameterName, StringComparison.OrdinalIgnoreCase)))
        ?? FindGlobal(parameterName);

    private AzParameter? FindGlobal(string parameterName) =>
        _root.GlobalParameters.FirstOrDefault(p =>
            p.AllNames().Any(n => n.Equals(parameterName, StringComparison.OrdinalIgnoreCase)));

    private AzParameter? FindParamOnPath(List<string> positional, string parameterName)
    {
        // walk the tree following positional and look for the parameter
        var node = _root;
        foreach (var p in positional)
        {
            var n = node.FindChild(p);
            if (n is null) break;
            node = n;
            var found = node.Parameters.FirstOrDefault(x =>
                x.AllNames().Any(a => a.Equals(parameterName, StringComparison.OrdinalIgnoreCase)));
            if (found is not null) return found;
        }

        return FindGlobal(parameterName);
    }
}