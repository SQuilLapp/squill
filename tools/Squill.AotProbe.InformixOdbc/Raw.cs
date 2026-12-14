using System.Runtime.InteropServices;
using System.Text;

namespace Squill.AotProbe.InformixOdbc;

/// <summary>Raw P/Invoke calls straight into the DB2 CLI driver.</summary>
internal static partial class Raw
{
    private const string Lib = "db2cli64.dll";
    private const short SqlHandleEnv = 1, SqlHandleDbc = 2, SqlHandleStmt = 3, SqlNtsL = -3; // SQL_NTS as nint below
    private const int SqlAttrOdbcVersion = 200, SqlOv3 = 3, SqlDriverNoPrompt = 0, SqlCWChar = -8;

    [LibraryImport(Lib)] private static partial short SQLAllocHandle(short type, nint input, out nint output);
    [LibraryImport(Lib)] private static partial short SQLSetEnvAttr(nint env, int attr, nint value, int length);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
    private static partial short SQLDriverConnectW(nint dbc, nint window, string input, short inputLength, nint output, short outputMax, nint outputLength, short completion);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
    private static partial short SQLExecDirectW(nint stmt, string sql, int length);
    [LibraryImport(Lib)] private static partial short SQLNumResultCols(nint stmt, out short count);
    [LibraryImport(Lib)] private static partial short SQLFetch(nint stmt);
    [LibraryImport(Lib)] private static partial short SQLGetData(nint stmt, ushort column, short targetType, Span<byte> buffer, nint bufferLength, out nint indicator);
    [LibraryImport(Lib)] private static partial short SQLFreeHandle(short type, nint handle);
    [LibraryImport(Lib)] private static partial short SQLGetDiagRecW(short type, nint handle, short record, Span<byte> state, out int native, Span<byte> message, short messageMax, out short length);

    public static void Run(string connectionString, string sql)
    {
        Check(SQLAllocHandle(SqlHandleEnv, 0, out var env), SqlHandleEnv, 0, "env");
        Check(SQLSetEnvAttr(env, SqlAttrOdbcVersion, SqlOv3, 0), SqlHandleEnv, env, "version");
        Check(SQLAllocHandle(SqlHandleDbc, env, out var dbc), SqlHandleEnv, env, "dbc");
        Check(SQLDriverConnectW(dbc, 0, connectionString, -3, 0, 0, 0, SqlDriverNoPrompt), SqlHandleDbc, dbc, "connect");
        Check(SQLAllocHandle(SqlHandleStmt, dbc, out var stmt), SqlHandleDbc, dbc, "stmt");
        Check(SQLExecDirectW(stmt, sql, -3), SqlHandleStmt, stmt, "exec");
        Check(SQLNumResultCols(stmt, out var columns), SqlHandleStmt, stmt, "cols");
        Span<char> buffer = stackalloc char[512];
        while (SQLFetch(stmt) == 0)
        {
            var cells = new string[columns];
            for (ushort c = 1; c <= columns; c++)
            {
                Check(SQLGetData(stmt, c, SqlCWChar, MemoryMarshal.AsBytes(buffer), 1024, out var indicator), SqlHandleStmt, stmt, "getdata");
                cells[c - 1] = (int)indicator == -1 ? "NULL" : new string(buffer[..buffer.IndexOf('\0')]);
            }

            Console.WriteLine("  " + string.Join(" | ", cells));
        }

        SQLFreeHandle(SqlHandleStmt, stmt);
        SQLFreeHandle(SqlHandleDbc, dbc);
        SQLFreeHandle(SqlHandleEnv, env);
    }

    private static void Check(short rc, short type, nint handle, string what)
    {
        if (rc is 0 or 1)
            return;
        Span<char> state = stackalloc char[6];
        Span<char> message = stackalloc char[512];
        var detail = "";
        if (handle != 0)
        {
            SQLGetDiagRecW(type, handle, 1, MemoryMarshal.AsBytes(state), out _, MemoryMarshal.AsBytes(message), 512, out _);
            detail = new string(state[..state.IndexOf('\0')]) + " " + new string(message[..message.IndexOf('\0')]);
        }

        throw new InvalidOperationException($"{what} failed rc={rc}: {detail}");
    }
}
