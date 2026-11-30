using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Squill.App.Avalonia.Controls;
using Squill.Core;
using Squill.Presentation.Results;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class GridCopyMenuUiTests
{
    private sealed class Source : IGridDataSource
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<ColumnInfo> Columns { get; } = [new("id", "int", typeof(int), false, 0)];
        public long RowCount => 3;
        public bool IsComplete => true;
        public bool IsTruncated => false;
        public object? GetCell(long row, int column) => row;
    }

    [Fact]
    public Task Right_click_in_the_cells_selects_the_cell_and_requests_the_copy_menu_and_Ctrl_Shift_C_repeats() => Headless.Session.Dispatch(() =>
    {
        var view = new DataGridView { DataSource = new Source() };
        var window = new Window { Width = 400, Height = 300, Content = view };
        window.Show();
        var menus = 0;
        var again = 0;
        view.Canvas.BodyMenuRequested += (_, _) => menus++;
        view.Canvas.CopyAgainRequested += (_, _) => again++;
        window.MouseDown(new Point(100, 60), MouseButton.Right);
        window.MouseUp(new Point(100, 60), MouseButton.Right);
        Assert.Equal(1, menus);
        Assert.True(view.Canvas.Selection.HasSelection);
        view.Canvas.Focus();
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(1, again);
        window.Close();
    }, TestContext.Current.CancellationToken);

    [Fact]
    public Task Ctrl_B_requests_the_foreign_key_jump_and_Ctrl_Shift_B_does_not() => Headless.Session.Dispatch(() =>
    {
        var view = new DataGridView { DataSource = new Source() };
        var window = new Window { Width = 400, Height = 300, Content = view };
        window.Show();
        var jumps = 0;
        view.Canvas.ForeignKeyRequested += (_, _) => jumps++;
        view.Canvas.ForeignKeyColumns = new HashSet<int> { 0 };
        view.Canvas.Focus();
        window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.Control);
        Assert.Equal(1, jumps);
        window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(1, jumps);
        window.Close();
    }, TestContext.Current.CancellationToken);
}
