using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Security;

namespace Squill.App.Avalonia.Views;

/// <summary>The user and role editor of the security tab, built in code from <see cref="RoleEditorViewModel"/>: the fields of the engine, the password typed twice and the member lists. It replaces the privilege matrix while open.</summary>
internal sealed class SecurityEditorPanel : UserControl
{
    private readonly RoleEditorViewModel _editor;
    private readonly IReadOnlyList<string> _roleNames;
    private StackPanel _members = new() { Spacing = 4 };
    private StackPanel _memberOf = new() { Spacing = 4 };
    private TextBlock _error = new();

    /// <summary>Builds the panel of one editor.</summary>
    /// <param name="editor">The editor to show.</param>
    /// <param name="roleNames">The roles a membership can be added with.</param>
    public SecurityEditorPanel(RoleEditorViewModel editor, IReadOnlyList<string> roleNames)
    {
        _editor = editor;
        _roleNames = roleNames;
        editor.Members.CollectionChanged += (_, _) => Lists();
        editor.MemberOf.CollectionChanged += (_, _) => Lists();
        Build();
    }

    private void Build()
    {
        var editor = _editor;
        _members = new StackPanel { Spacing = 4 };
        _memberOf = new StackPanel { Spacing = 4 };
        _error = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("SquillDangerBrush"));
        var form = new StackPanel { Spacing = 10, Margin = new Thickness(24, 16), MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };
        form.Children.Add(Field("security.editor.name", Text(editor.Name, v => editor.Name = v, !editor.IsNew)));
        if (editor.ShowHost)
            form.Children.Add(Field("security.editor.host", Text(editor.Host, v => editor.Host = v, false)));
        form.Children.Add(Check("security.editor.canLogin", editor.CanLogin, v => { editor.CanLogin = v; Build(); }));
        if (editor.ShowPassword)
        {
            form.Children.Add(Field("security.editor.password", Password(editor.Password, v => editor.Password = v)));
            form.Children.Add(Field("security.editor.passwordConfirm", Password(editor.PasswordConfirm, v => editor.PasswordConfirm = v)));
        }

        if (editor.ShowSuperuser)
            form.Children.Add(Check("security.editor.superuser", editor.Superuser, v => editor.Superuser = v));
        if (editor.ShowPostgresOptions)
        {
            form.Children.Add(Check("security.editor.createDb", editor.CreateDb == true, v => editor.CreateDb = v));
            form.Children.Add(Check("security.editor.createRole", editor.CreateRole == true, v => editor.CreateRole = v));
            var until = new CalendarDatePicker { SelectedDate = editor.ValidUntil };
            until.SelectedDateChanged += (_, _) => editor.ValidUntil = until.SelectedDate;
            form.Children.Add(Field("security.editor.validUntil", until));
        }

        if (editor.ShowConnectionLimit)
        {
            var limit = new NumericUpDown { Value = editor.ConnectionLimit, Minimum = 0, FormatString = "0" };
            limit.ValueChanged += (_, e) => editor.ConnectionLimit = e.NewValue is { } v ? (int)v : null;
            form.Children.Add(Field("security.editor.limit", limit));
        }

        form.Children.Add(Heading("security.editor.members"));
        form.Children.Add(_members);
        form.Children.Add(Adder(editor.AddMember));
        form.Children.Add(Heading("security.editor.memberOf"));
        form.Children.Add(_memberOf);
        form.Children.Add(Adder(editor.AddMemberOf));
        form.Children.Add(_error);
        var accept = new Button { Content = UiText.Get("security.editor.accept") };
        accept.Classes.Add("accent");
        accept.Click += (_, _) => { editor.AcceptCommand.Execute(null); _error.Text = editor.Error; };
        var cancel = new Button { Content = UiText.Get("security.editor.cancel") };
        cancel.Click += (_, _) => editor.CancelCommand.Execute(null);
        form.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { accept, cancel } });
        Lists();
        Content = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private static StackPanel Field(string key, Control input)
    {
        AutomationProperties.SetName(input, UiText.Get(key));
        return new StackPanel { Spacing = 2, Children = { new TextBlock { Text = UiText.Get(key), FontSize = 12 }, input } };
    }

    private static TextBlock Heading(string key) => new() { Text = UiText.Get(key), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };

    private static TextBox Text(string value, Action<string> set, bool readOnly)
    {
        var box = new TextBox { Text = value, IsReadOnly = readOnly };
        box.TextChanged += (_, _) => set(box.Text ?? "");
        return box;
    }

    // Passwords are only ever shown masked.
    private static TextBox Password(string value, Action<string> set)
    {
        var box = new TextBox { Text = value, PasswordChar = '•' };
        box.TextChanged += (_, _) => set(box.Text ?? "");
        return box;
    }

    private static CheckBox Check(string key, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = UiText.Get(key), IsChecked = value, MinWidth = 0 };
        box.IsCheckedChanged += (_, _) => set(box.IsChecked == true);
        return box;
    }

    // The combo lists the existing roles and is not editable: a member is picked, never typed.
    private StackPanel Adder(Action<string> add)
    {
        var combo = new ComboBox { MinWidth = 220, ItemsSource = _roleNames.ToList() };
        var button = new Button { Content = UiText.Get("security.editor.add") };
        button.Click += (_, _) =>
        {
            var text = (combo.SelectedItem as string ?? "").Trim();
            if (text.Length > 0)
                add(text);
        };
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { combo, button } };
    }

    private void Lists()
    {
        Fill(_members, _editor.Members, _editor.RemoveMember);
        Fill(_memberOf, _editor.MemberOf, _editor.RemoveMemberOf);
    }

    private static void Fill(StackPanel target, IEnumerable<string> names, Action<string> remove)
    {
        target.Children.Clear();
        foreach (var name in names.ToList())
        {
            var button = new Button { Content = "×", Padding = new Thickness(6, 0) };
            AutomationProperties.SetName(button, UiText.Get("security.editor.remove") + " " + name);
            button.Click += (_, _) => remove(name);
            target.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }, button } });
        }
    }
}
