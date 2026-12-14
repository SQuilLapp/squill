namespace Squill.Presentation.Results;

/// <summary>The text formats the selected rows of a grid can be copied as.</summary>
public enum RowTextFormat
{
    /// <summary>Tab-separated cells, nulls empty.</summary>
    Tsv,

    /// <summary>RFC 4180 CSV with a header row.</summary>
    Csv,

    /// <summary>A JSON array of objects.</summary>
    Json,

    /// <summary>A Markdown pipe table.</summary>
    Markdown,

    /// <summary>One <c>INSERT</c> statement per row.</summary>
    Insert,

    /// <summary>One <c>UPDATE</c> statement per row, keyed by the primary key; needs a known source table.</summary>
    Update,

    /// <summary>One <c>DELETE</c> statement per row, keyed by the primary key; needs a known source table.</summary>
    Delete,

    /// <summary>The values of the first selected column as <c>(v1, v2, ...)</c>.</summary>
    SqlInList,
}

/// <summary>The text of a copy and whether the row cap cut it short.</summary>
/// <param name="Text">The text for the clipboard; empty when the format is unavailable or nothing is selected.</param>
/// <param name="Rows">The number of rows written.</param>
/// <param name="Capped"><see langword="true"/> when the selection held more than <see cref="RowTextFormats.MaxRows"/> rows.</param>
public sealed record RowTextResult(string Text, long Rows, bool Capped);

/// <summary>What <see cref="Query.ResultViewModel.CopyAsCommand"/> hands to the head.</summary>
/// <param name="Text">The text for the clipboard.</param>
/// <param name="Notice">A message to show (the row cap was hit), or <see langword="null"/>.</param>
public sealed record CopyAsRequest(string Text, string? Notice);
