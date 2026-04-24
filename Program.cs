using Spectre.Console;
using SpectreDraft.Completion;

AnsiConsole.MarkupLine("[bold]Azure CLI autocomplete[/] — start typing a command. [grey](Esc or Ctrl+C to cancel)[/]");

var completer = new AzCompleter(AzCommandTree.LoadEmbedded());
var prompt = new AutocompletePrompt("az ", completer);

var commandLine = prompt.Show();

if (string.IsNullOrWhiteSpace(commandLine))
{
    AnsiConsole.MarkupLine("[red]Cancelled.[/]");
    return;
}

AnsiConsole.MarkupLine($"[green]Would run:[/] [bold]az {Markup.Escape(commandLine)}[/]");
