using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Query;

/// <summary>One row of the query parameters panel: the value typed for a named parameter, or NULL.</summary>
public sealed partial class ParameterRowViewModel : ObservableObject
{
    /// <summary>Creates a row.</summary>
    /// <param name="name">Parameter name without its sigil.</param>
    /// <param name="text">Initial text, usually the value of the previous run.</param>
    /// <param name="isNull">Whether NULL is passed initially.</param>
    public ParameterRowViewModel(string name, string? text, bool isNull)
    {
        Name = name;
        Text = text;
        IsNull = isNull;
    }

    /// <summary>Gets the parameter name without its sigil.</summary>
    public string Name { get; }

    /// <summary>Gets or sets the typed value; <see langword="null"/> or empty counts as missing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError))]
    public partial string? Text { get; set; }

    /// <summary>Gets or sets whether NULL is sent instead of the text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError), nameof(IsValueEnabled))]
    public partial bool IsNull { get; set; }

    /// <summary>Gets the labels of the type hints, in the order of <see cref="HintIndex"/> (text, number, date, bool).</summary>
    public static IReadOnlyList<string> Hints => [UiText.Get("editor.hintText"), UiText.Get("editor.hintNumber"), UiText.Get("editor.hintDate"), UiText.Get("editor.hintBool")];

    /// <summary>Gets whether this row is a <c>${name}</c> text variable, inserted verbatim before the run.</summary>
    public bool IsVariable => Name.StartsWith("${", StringComparison.Ordinal);

    /// <summary>Gets the text shown in front of the value: the variable as written, or the parameter with a colon.</summary>
    public string Label => IsVariable ? Name : ":" + Name;

    /// <summary>Gets whether this row is a bound parameter (it has a NULL option and a type hint).</summary>
    public bool IsBound => !IsVariable;

    /// <summary>Gets the badge shown on a text variable row.</summary>
    public string Badge => IsVariable ? UiText.Get("editor.textVariable") : "";

    /// <summary>Gets or sets the type hint (0 text, 1 number, 2 date, 3 bool) used only to validate the input.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError))]
    public partial int HintIndex { get; set; }

    /// <summary>Gets whether the value field accepts input (it does not while NULL is passed).</summary>
    public bool IsValueEnabled => IsVariable || !IsNull;

    /// <summary>Gets the validation message, or <see langword="null"/> when the row can run.</summary>
    public string? Error
    {
        get
        {
            if (IsVariable)
                return string.IsNullOrEmpty(Text) ? UiText.Get("editor.valueRequired")
                    : Text.AsSpan().IndexOfAny(';', '\r', '\n') >= 0 ? UiText.Get("editor.variableUnsafe") : null;
            if (IsNull)
                return null;
            if (string.IsNullOrEmpty(Text))
                return UiText.Get("editor.valueRequired");
            var valid = HintIndex switch
            {
                1 => decimal.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
                2 => DateTime.TryParse(Text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                3 => Text.Trim().ToLowerInvariant() is "true" or "false" or "0" or "1",
                _ => true,
            };
            return valid ? null : UiText.Format("editor.invalidValue", Hints[HintIndex]);
        }
    }

    /// <summary>Gets whether <see cref="Error"/> is set.</summary>
    public bool HasError => Error is not null;

    internal ParameterValue ToValue() => new(Name, Text, IsBound && IsNull);
}
