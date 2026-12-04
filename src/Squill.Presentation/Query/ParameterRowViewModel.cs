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
    /// <param name="hintIndex">Initial type hint (0 text, 1 number, 2 date, 3 bool), usually the one of the previous run.</param>
    public ParameterRowViewModel(string name, string? text, bool isNull, int hintIndex = 0)
    {
        Name = name;
        Text = text;
        IsNull = isNull;
        HintIndex = hintIndex;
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

    /// <summary>Gets or sets the type hint (0 text, 1 number, 2 date, 3 bool) that validates the input and the type the value is bound with.</summary>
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

    internal ParameterValue ToValue()
    {
        var isNull = IsBound && IsNull;
        object? typed = null;
        if (IsBound && !isNull && Text is { } text)
        {
            typed = HintIndex switch
            {
                1 => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l
                    : decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : null,
                2 => DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
                3 => text.Trim().ToLowerInvariant() switch { "true" or "1" => true, "false" or "0" => false, _ => null },
                _ => null,
            };
        }

        return new ParameterValue(Name, Text, isNull, typed);
    }

    /// <summary>Gets the type hint that produces a bound value of the given type again.</summary>
    /// <param name="value">The value bound by the previous run, or <see langword="null"/>.</param>
    /// <returns>1 for a number, 2 for a date, 3 for a bool, 0 (text) otherwise.</returns>
    internal static int HintOf(object? value) => value switch { long or decimal => 1, DateTime => 2, bool => 3, _ => 0 };
}
