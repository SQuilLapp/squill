using System.Text.RegularExpressions;
using Squill.App.WinUI.Services;
using Squill.Presentation.Keymap;
using Xunit;

namespace Squill.App.WinUI.Tests;

/// <summary>Guards the WinUI head: every shortcut comes from the keymap, and what a gesture names maps to a virtual key.</summary>
public partial class KeymapKeyTests
{
    // Keys any file may compare: modifier state queries, the reserved Enter and Escape (dialogs), list navigation and the text-editing
    // chords that the OS and text controls own (the keymap refuses to assign them).
    private static readonly HashSet<string> Everywhere =
    [
        "Control", "Shift", "Menu", "RightMenu", "LeftWindows", "RightWindows",
        "Enter", "Escape", "Tab", "Space", "Up", "Down", "Left", "Right", "Home", "End", "PageUp", "PageDown",
        "A", "C", "V", "X", "Z", "Y", "Back",
    ];

    // Files with keys of their own, each for a reason that the keymap does not cover.
    private static readonly Dictionary<string, string[]> Extra = new()
    {
        ["DataGridCanvas.cs"] = ["Application", "F10"], // the context-menu key, owned by the OS
        ["DataGridView.cs"] = ["Insert"], // Shift+Insert paste in the cell text editor
        ["ErDiagramCanvas.cs"] = ["Number0", "NumberPad0"], // Ctrl+0 zoom reset of the diagram
        ["MainWindow.Home.cs"] = ["Number0"], // Ctrl+1..9 open the numbered recent cards, shown on the cards
        ["CommandPalette.cs"] = ["F5", "Delete", "Insert"], // the palette is a modal with its own navigation
        ["KeyCodes.cs"] = [],
        ["KeymapInput.cs"] = [],
    };

    [GeneratedRegex(@"VirtualKey\.(\w+)|\(VirtualKey\)\s*\d+")]
    private static partial Regex Key();

    private static string SourceRoot()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "Squill.slnx")))
            root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        return Path.Combine(root, "src", "Squill.App.WinUI");
    }

    [Fact]
    public void No_hard_coded_shortcut_key_remains_outside_the_allow_list()
    {
        var src = SourceRoot();
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(src, file);
            var name = Path.GetFileName(file);
            if (relative.StartsWith("obj", StringComparison.Ordinal) || relative.StartsWith("bin", StringComparison.Ordinal)
                || relative.StartsWith("Editors", StringComparison.Ordinal)) // editor-internal keys are not remappable
            {
                continue;
            }

            Extra.TryGetValue(name, out var own);
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (Match m in Key().Matches(lines[i]))
                {
                    var key = m.Groups[1].Value;
                    if (key.Length == 0 || (!Everywhere.Contains(key) && own?.Contains(key) != true))
                        offenders.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Every_default_gesture_has_a_virtual_key_that_names_it_back()
    {
        foreach (var action in KeymapService.Defaults)
        {
            Assert.True(KeyGesture.TryParse(action.Default, out var gesture), action.Id);
            var code = KeyCodes.CodeOf(gesture.Key);
            Assert.True(code is not null, $"{action.Id}: {gesture.Key}");
            Assert.Equal(gesture.Key, KeyCodes.NameOf(code!.Value));
        }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(18)]
    [InlineData(165)]
    public void Modifier_keys_never_form_a_gesture(int code) => Assert.True(KeyCodes.IsModifier(code));

    [Fact]
    public void Settings_page_builds_the_keymap_rows_in_code_and_records_through_the_view_model()
    {
        var code = File.ReadAllText(Path.Combine(SourceRoot(), "Views", "SettingsWindow.xaml.cs"));

        Assert.DoesNotContain("ItemsSource", code);
        Assert.Contains("CaptureGesture = CaptureAsync", code);
        Assert.Contains("RecordCommand.ExecuteAsync", code);
        Assert.Contains("ResetAllCommand", code);
    }

    [Fact]
    public void Menus_and_chips_read_their_shortcut_from_the_keymap()
    {
        var src = SourceRoot();
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                continue;
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("Shortcut\")", text, StringComparison.Ordinal);
            Assert.DoesNotContain("QueryTabViewModel.CommitShortcut", text, StringComparison.Ordinal);
        }
    }
}
