using Spectre.Console;
using Spectre.Console.Rendering;

namespace SpectreDraft.Completion;

public sealed class AutocompletePrompt
{
    private readonly string _promptPrefix;
    private readonly AzCompleter _completer;
    private readonly int _maxSuggestions;

    public AutocompletePrompt(string promptPrefix, AzCompleter completer, int maxSuggestions = 8)
    {
        _promptPrefix = promptPrefix;
        _completer = completer;
        _maxSuggestions = maxSuggestions;
    }

    public string? Show()
    {
        var buffer = "";
        int caret = 0;
        int selected = 0;
        bool popupOpen = true;
        string? cancelled = null;

        IReadOnlyList<Suggestion> suggestions = Array.Empty<Suggestion>();
        int replaceStart = 0, replaceEnd = 0;

        void Recompute()
        {
            var r = _completer.GetSuggestions(buffer, caret);
            suggestions = r.Items;
            replaceStart = r.ReplaceStart;
            replaceEnd = r.ReplaceEnd;
            if (selected >= suggestions.Count) selected = 0;
            if (selected < 0) selected = 0;
        }

        Recompute();

        AnsiConsole.Live(Render(buffer, caret, suggestions, selected, popupOpen))
            .AutoClear(false)
            .Overflow(VerticalOverflow.Ellipsis)
            .Cropping(VerticalOverflowCropping.Bottom)
            .Start(ctx =>
            {
                while (true)
                {
                    var key = Console.ReadKey(intercept: true);

                    if (key.Key == ConsoleKey.Enter)
                    {
                        // If popup open AND user navigated (selected > 0) accept; else submit line.
                        if (popupOpen && suggestions.Count > 0 && selected > 0)
                        {
                            Accept();
                            Recompute();
                        }
                        else
                        {
                            break;
                        }
                    }
                    else if (key.Key == ConsoleKey.Escape)
                    {
                        if (popupOpen) { popupOpen = false; }
                        else { cancelled = null; buffer = ""; break; }
                    }
                    else if (key.Key == ConsoleKey.Tab)
                    {
                        if (!popupOpen) { popupOpen = true; Recompute(); }
                        if (suggestions.Count > 0)
                        {
                            Accept();
                            Recompute();
                        }
                    }
                    else if (key.Key == ConsoleKey.Spacebar && (key.Modifiers & ConsoleModifiers.Control) != 0)
                    {
                        popupOpen = true;
                        Recompute();
                    }
                    else if (key.Key == ConsoleKey.UpArrow)
                    {
                        if (popupOpen && suggestions.Count > 0)
                            selected = (selected - 1 + suggestions.Count) % suggestions.Count;
                    }
                    else if (key.Key == ConsoleKey.DownArrow)
                    {
                        if (popupOpen && suggestions.Count > 0)
                            selected = (selected + 1) % suggestions.Count;
                    }
                    else if (key.Key == ConsoleKey.LeftArrow)
                    {
                        if (caret > 0) caret--;
                        Recompute();
                    }
                    else if (key.Key == ConsoleKey.RightArrow)
                    {
                        if (caret < buffer.Length) caret++;
                        Recompute();
                    }
                    else if (key.Key == ConsoleKey.Home)
                    {
                        caret = 0;
                        Recompute();
                    }
                    else if (key.Key == ConsoleKey.End)
                    {
                        caret = buffer.Length;
                        Recompute();
                    }
                    else if (key.Key == ConsoleKey.Backspace)
                    {
                        if (caret > 0)
                        {
                            buffer = buffer.Remove(caret - 1, 1);
                            caret--;
                            popupOpen = true;
                            Recompute();
                        }
                    }
                    else if (key.Key == ConsoleKey.Delete)
                    {
                        if (caret < buffer.Length)
                        {
                            buffer = buffer.Remove(caret, 1);
                            Recompute();
                        }
                    }
                    else if ((key.Modifiers & ConsoleModifiers.Control) != 0 && key.Key == ConsoleKey.C)
                    {
                        cancelled = null; buffer = ""; break;
                    }
                    else if (!char.IsControl(key.KeyChar))
                    {
                        buffer = buffer.Insert(caret, key.KeyChar.ToString());
                        caret++;
                        popupOpen = true;
                        Recompute();
                    }

                    ctx.UpdateTarget(Render(buffer, caret, suggestions, selected, popupOpen));
                }
            });

        if (cancelled is null && string.IsNullOrEmpty(buffer)) return null;
        return buffer;

        void Accept()
        {
            var chosen = suggestions[selected];
            // Replace buffer[replaceStart..replaceEnd] with chosen.InsertText
            var before = buffer.Substring(0, replaceStart);
            var after  = replaceEnd <= buffer.Length ? buffer.Substring(replaceEnd) : "";
            var insert = chosen.InsertText;

            // Auto-append a space after commands/parameters for convenience if none follows
            bool appendSpace = (chosen.Kind is SuggestionKind.Command or SuggestionKind.ParameterName)
                               && (after.Length == 0 || after[0] != ' ');
            if (appendSpace) insert += " ";

            buffer = before + insert + after;
            caret = before.Length + insert.Length;
            selected = 0;
        }
    }

    private IRenderable Render(
        string buffer, int caret,
        IReadOnlyList<Suggestion> suggestions, int selected,
        bool popupOpen)
    {
        // Render input line with caret marker (reverse-video block at caret position).
        var line = new Markup(BuildInputMarkup(buffer, caret));

        var rows = new List<IRenderable> { line };

        if (popupOpen && suggestions.Count > 0)
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .BorderColor(Color.Grey)
                .HideHeaders()
                .AddColumn(new TableColumn("kind").NoWrap())
                .AddColumn(new TableColumn("name").NoWrap())
                .AddColumn(new TableColumn("desc"));

            int take = Math.Min(_maxSuggestions, suggestions.Count);
            // keep `selected` in the visible window
            int startIdx = 0;
            if (selected >= take) startIdx = selected - take + 1;

            for (int i = 0; i < take; i++)
            {
                int idx = startIdx + i;
                if (idx >= suggestions.Count) break;
                var s = suggestions[idx];
                var kindMarkup = s.Kind switch
                {
                    SuggestionKind.Command => "[blue]Command[/]",
                    SuggestionKind.ParameterName    => "[yellow]Parameter[/]",
                    SuggestionKind.ParameterValue   => "[green]Value[/]",
                    _ => ""
                };
                var name = Markup.Escape(s.Display);
                var desc = Markup.Escape(s.Description ?? "");

                if (idx == selected)
                {
                    name = $"[black on aqua]{name}[/]";
                    desc = $"[black on aqua]{desc}[/]";
                }
                table.AddRow(new Markup(kindMarkup), new Markup(name), new Markup(desc));
            }

            var footer = new Markup(
                $"[grey]{suggestions.Count} suggestion(s) · ↑/↓ navigate · Tab/Enter accept · Esc close · Ctrl+C cancel[/]");
            rows.Add(table);
            rows.Add(footer);
        }
        else
        {
            rows.Add(new Markup("[grey]Type to search · Ctrl+Space suggestions · Enter to run · Esc/Ctrl+C cancel[/]"));
        }

        return new Rows(rows);
    }

    private string BuildInputMarkup(string buffer, int caret)
    {
        var prefix = $"[bold aqua]{Markup.Escape(_promptPrefix)}[/]";
        string body;
        if (caret >= buffer.Length)
        {
            body = $"{Markup.Escape(buffer)}[invert] [/]";
        }
        else
        {
            var before = Markup.Escape(buffer.Substring(0, caret));
            var at     = Markup.Escape(buffer.Substring(caret, 1));
            var after  = Markup.Escape(buffer.Substring(caret + 1));
            body = $"{before}[invert]{at}[/]{after}";
        }
        return prefix + body;
    }
}

