using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Squill.App.Avalonia.Services;
using Squill.Platform.Files;
using Squill.Presentation.Keymap;
using Xunit;
using GestureKey = Squill.Presentation.Keymap.KeyGesture;

namespace Squill.App.Avalonia.Tests;

/// <summary>Guards the Avalonia head: every shortcut comes from the keymap, and what a gesture names maps to an Avalonia key.</summary>
[Collection("Headless")]
public sealed partial class KeymapKeyTests
{
    // Keys any file may compare: modifier keys, the reserved Enter and Escape (dialogs), list navigation and the text-editing
    // chords that the OS and text controls own (the keymap refuses to assign them).
    private static readonly HashSet<string> Everywhere =
    [
        "LeftCtrl", "RightCtrl", "LeftShift", "RightShift", "LWin", "RWin", "RightAlt",
        "Enter", "Escape", "Tab", "Space", "Up", "Down", "Left", "Right", "Home", "End", "PageUp", "PageDown",
        "A", "C", "V", "X", "Z", "Y", "Back",
    ];

    // Files with keys of their own, each for a reason that the keymap does not cover.
    private static readonly Dictionary<string, string[]> Extra = new()
    {
        ["DataGridCanvas.cs"] = ["Apps", "F10"], // the context-menu key, owned by the OS
        ["DataGridView.cs"] = ["Insert"], // Shift+Insert paste in the cell text editor
        ["ErDiagramCanvas.cs"] = ["D0", "NumPad0"], // Ctrl+0 zoom reset of the diagram
        ["MainWindow.Home.cs"] = ["D0"], // Ctrl+1..9 open the numbered recent cards, shown on the cards
        ["CommandPalette.cs"] = ["F5", "Delete"], // the palette is a modal with its own navigation
    };

    [GeneratedRegex(@"(?<![\w.])Key\.(\w+)")]
    private static partial Regex KeyUse();

    private sealed class MemoryStore : IKeymapStore
    {
        public List<KeymapOverride> Items { get; set; } = [];

        public Task<IReadOnlyList<KeymapOverride>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<KeymapOverride>>(Items);

        public Task SaveAsync(IReadOnlyList<KeymapOverride> entries, CancellationToken ct)
        {
            Items = [.. entries];
            return Task.CompletedTask;
        }
    }

    private static GestureKey G(string text) => GestureKey.TryParse(text, out var g) ? g : throw new InvalidOperationException(text);

    private static string SourceRoot()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "Squill.slnx")))
            root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        return Path.Combine(root, "src", "Squill.App.Avalonia");
    }

    [Fact]
    public void No_hard_coded_shortcut_key_remains_outside_the_allow_list()
    {
        var src = SourceRoot();
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal)))
        {
            var relative = Path.GetRelativePath(src, file);
            var name = Path.GetFileName(file);
            if (relative.StartsWith("obj", StringComparison.Ordinal) || relative.StartsWith("bin", StringComparison.Ordinal)
                || relative.StartsWith("Editors", StringComparison.Ordinal)) // editor-internal keys are not remappable
            {
                continue;
            }

            if (name is "KeyNames.cs" or "KeymapInput.cs") // the mapping itself
                continue;
            Extra.TryGetValue(name, out var own);
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (Match m in KeyUse().Matches(lines[i]))
                {
                    var key = m.Groups[1].Value;
                    if (!Everywhere.Contains(key) && own?.Contains(key) != true)
                        offenders.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }

                // A XAML key binding or menu gesture hard-codes a shortcut too (Escape is reserved and stays).
                if (name.EndsWith(".axaml", StringComparison.Ordinal) && Regex.IsMatch(lines[i], @"(<KeyBinding|InputGesture=)") && !lines[i].Contains("\"Escape\"") && name != "StyleGallery.axaml")
                    offenders.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
            }
        }

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Every_default_gesture_has_an_avalonia_key_that_names_it_back()
    {
        foreach (var action in KeymapService.Defaults)
        {
            var gesture = G(action.Default);
            var key = KeyNames.KeyOf(gesture.Key);
            Assert.True(key is not null, $"{action.Id}: {gesture.Key}");
            Assert.Equal(gesture.Key, KeyNames.NameOf(key!.Value));
        }
    }

    [Theory]
    [InlineData(Key.LeftCtrl)]
    [InlineData(Key.RightShift)]
    [InlineData(Key.LWin)]
    [InlineData(Key.RightAlt)]
    public void Modifier_keys_never_form_a_gesture(Key key) => Assert.Null(KeyNames.NameOf(key));

    [Theory]
    [InlineData(false, KeyModifiers.Control, GestureModifiers.Ctrl)]
    [InlineData(true, KeyModifiers.Meta, GestureModifiers.Ctrl)]
    [InlineData(true, KeyModifiers.Control, GestureModifiers.Meta)]
    [InlineData(false, KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt, GestureModifiers.Ctrl | GestureModifiers.Shift | GestureModifiers.Alt)]
    public void Modifiers_convert_both_ways_and_Command_is_Ctrl_on_macOS(bool macOS, KeyModifiers keys, GestureModifiers gesture)
    {
        Assert.Equal(gesture, KeyNames.ToGestureModifiers(keys, macOS));
        Assert.Equal(keys, KeyNames.ToKeyModifiers(gesture, macOS));
    }

    [Fact]
    public void Right_Alt_with_Ctrl_is_AltGr_and_never_a_gesture()
    {
        Assert.Null(KeymapInput.From(Key.C, KeyModifiers.Control | KeyModifiers.Alt, rightAltDown: true));
        if (!OperatingSystem.IsMacOS())
            Assert.Equal(G("Ctrl+Alt+C"), KeymapInput.From(Key.C, KeyModifiers.Control | KeyModifiers.Alt, rightAltDown: false));
    }

    [Fact]
    public Task A_remapped_action_fires_on_its_new_key_only_and_the_hint_follows() => Headless.Session.Dispatch(async () =>
    {
        var service = new KeymapService(new MemoryStore());
        KeymapInput.Service = service;
        try
        {
            var runs = 0;
            var window = new Window { Width = 200, Height = 100, Content = new Panel() };
            new KeyBindingSet(window).Add("query.run", () => runs++);
            var chip = new TextBlock();
            KeymapInput.Follow(window, () => chip.Text = KeymapInput.Display("query.run"));
            window.Show();

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
            Assert.Equal(1, runs);
            Assert.Equal("Ctrl+Enter", chip.Text);

            await service.SetAsync("query.run", G("Ctrl+R"), CancellationToken.None);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
            Assert.Equal(1, runs);
            window.KeyPressQwerty(PhysicalKey.R, RawInputModifiers.Control);
            Assert.Equal(2, runs);
            Assert.Equal("Ctrl+R", chip.Text);

            await service.ResetAsync("query.run", CancellationToken.None);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
            Assert.Equal(3, runs);
        }
        finally
        {
            KeymapInput.Service = new KeymapService(new MemoryStore());
        }
    }, TestContext.Current.CancellationToken);

    [Fact]
    public Task A_binding_leaves_the_key_free_while_its_command_cannot_run() => Headless.Session.Dispatch(() =>
    {
        KeymapInput.Service = new KeymapService(new MemoryStore());
        var runs = 0;
        var allowed = false;
        var window = new Window { Width = 200, Height = 100, Content = new Panel() };
        new KeyBindingSet(window).Add("query.run", () => runs++, () => allowed);
        window.Show();

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        allowed = true;
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);

        Assert.Equal(1, runs);
    }, TestContext.Current.CancellationToken);

    [Fact]
    public Task The_settings_page_lists_the_actions_and_records_a_new_shortcut() => Headless.Session.Dispatch(async () =>
    {
        var service = new KeymapService(new MemoryStore());
        KeymapInput.Service = service;
        try
        {
            var window = new Squill.App.Avalonia.Views.SettingsWindow { Keymap = new KeymapViewModel(service) };
            window.Show();
            var rows = window.FindControl<StackPanel>("KeymapRows")!;
            Assert.Equal(KeymapService.Defaults.Count, rows.Children.Count);

            window.FindControl<RadioButton>("NavKeymap")!.IsChecked = true;
            Assert.True(window.FindControl<StackPanel>("PageKeymap")!.IsVisible);

            var run = rows.Children.OfType<Grid>().First(g => g.Children.OfType<Button>().First().Content as string == "Ctrl+Enter");
            run.Children.OfType<Button>().First().RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.KeyPressQwerty(PhysicalKey.R, RawInputModifiers.Control);
            for (var i = 0; i < 50 && service.Display("query.run") != "Ctrl+R"; i++)
                await Task.Delay(20);

            Assert.Equal("Ctrl+R", service.Display("query.run"));
        }
        finally
        {
            KeymapInput.Service = new KeymapService(new MemoryStore());
        }
    }, TestContext.Current.CancellationToken);

    [Fact]
    public void Catalog_shortcut_texts_and_commit_constants_are_gone()
    {
        foreach (var file in Directory.EnumerateFiles(SourceRoot(), "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal)))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                continue;
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("QueryTabViewModel.CommitShortcut", text, StringComparison.Ordinal);
            Assert.False(Regex.IsMatch(text, @"loc:Text \w+\.\w*Shortcut"), file);
        }
    }
}
