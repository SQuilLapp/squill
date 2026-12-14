using System.Runtime.InteropServices;

namespace Squill.Data.Informix;

/// <summary>Source-generated P/Invoke straight into IBM's <c>db2cli64.dll</c> (no driver manager, no registry), located by <see cref="ClidriverLocator"/>.</summary>
internal static partial class OdbcNative
{
    /// <summary>The library name the resolver maps to the bundled <c>clidriver</c> folder.</summary>
    internal const string Library = "db2cli64.dll";

    static OdbcNative() =>
        NativeLibrary.SetDllImportResolver(typeof(OdbcNative).Assembly, (name, _, _) =>
            name == Library ? NativeLibrary.Load(ClidriverLocator.LibraryPath()) : 0);

    [LibraryImport(Library)] internal static partial short SQLAllocHandle(short handleType, nint input, out nint output);
    [LibraryImport(Library)] internal static partial short SQLFreeHandle(short handleType, nint handle);
    [LibraryImport(Library)] internal static partial short SQLSetEnvAttr(nint env, int attribute, nint value, int length);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial short SQLDriverConnectW(nint connection, nint window, string input, short inputLength, nint output, short outputMax, nint outputLength, short completion);
    [LibraryImport(Library)] internal static partial short SQLDisconnect(nint connection);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)] internal static partial short SQLExecDirectW(nint statement, string sql, int length);
    [LibraryImport(Library)] internal static partial short SQLNumResultCols(nint statement, out short count);
    [LibraryImport(Library)]
    internal static partial short SQLDescribeColW(nint statement, ushort column, Span<byte> name, short nameMax, out short nameLength, out short dataType, nint size, nint decimals, nint nullable);
    [LibraryImport(Library)] internal static partial short SQLFetch(nint statement);
    [LibraryImport(Library)] internal static partial short SQLGetData(nint statement, ushort column, short targetType, Span<byte> buffer, nint bufferLength, ref nint indicator);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)] internal static partial short SQLPrepareW(nint statement, string sql, int length);
    [LibraryImport(Library)]
    internal static partial short SQLBindParameter(nint statement, ushort number, short inputOutputType, short valueType, short parameterType, nuint columnSize, short decimalDigits, nint value, nint bufferLength, nint indicator);
    [LibraryImport(Library)] internal static partial short SQLExecute(nint statement);
    [LibraryImport(Library)] internal static partial short SQLCancel(nint statement);
    [LibraryImport(Library)] internal static partial short SQLSetConnectAttrW(nint connection, int attribute, nint value, int length);
    [LibraryImport(Library)] internal static partial short SQLEndTran(short handleType, nint handle, short completionType);
    [LibraryImport(Library)] internal static partial short SQLMoreResults(nint statement);
    [LibraryImport(Library)] internal static partial short SQLRowCount(nint statement, ref nint rows);
    [LibraryImport(Library)] internal static partial short SQLCloseCursor(nint statement);
    [LibraryImport(Library)]
    internal static partial short SQLGetDiagRecW(short handleType, nint handle, short record, Span<byte> state, out int native, Span<byte> message, short messageMax, out short length);

    private const int LcAll = 0;

    [LibraryImport("ucrtbase.dll", EntryPoint = "setlocale", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SetLocale(int category, string locale);

    /// <summary>Puts the C runtime back to the "C" locale after the driver changed it (see <see cref="OdbcApi.DriverConnect"/>).</summary>
    /// <remarks>
    /// The setting is process-global, so another thread formatting during the connect window (a few milliseconds, the restore runs on the calling thread right after the call) could still see the user locale.
    /// That is acceptable: "C" is the default locale of a .NET and WinUI process, nothing in the app relies on any other C runtime locale, and the managed code uses its own culture data.
    /// Measured against the Informix developer server: connect is the only driver call that changes it; execute, fetch, cancel, a SQL error, transactions and disconnect leave it at "C".
    /// </remarks>
    internal static void RestoreCLocale() => SetLocale(LcAll, "C");
}
