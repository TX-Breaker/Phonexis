using System.Text.RegularExpressions;
using Phonexis.ViewModels;

namespace Phonexis.Tests;

/// <summary>
/// WPF swallows a binding to a command that does not exist: the button renders and does nothing.
/// Every *Command bound in the main window must exist on MainViewModel.
/// </summary>
public class XamlBindingTests
{
    private static string RepoFile(params string[] parts) =>
        Path.Combine(new[] { AppContext.BaseDirectory, "..", "..", "..", "..", ".." }.Concat(parts).ToArray());

    [Fact]
    public void Every_command_bound_in_the_main_window_exists_on_the_view_model()
    {
        var xaml = File.ReadAllText(RepoFile("src", "Phonexis", "MainWindow.xaml"));
        var bound = Regex.Matches(xaml, @"\{Binding (?:DataContext\.)?(\w+Command)\b")
                         .Select(m => m.Groups[1].Value).Distinct().ToList();

        Assert.NotEmpty(bound);
        var missing = bound.Where(name => typeof(MainViewModel).GetProperty(name) == null).ToList();
        Assert.True(missing.Count == 0, "Commands bound in MainWindow.xaml but missing on MainViewModel: " + string.Join(", ", missing));
    }
}
