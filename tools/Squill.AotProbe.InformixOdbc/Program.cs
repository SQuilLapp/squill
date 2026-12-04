using System.Data.Odbc;
using System.Runtime.InteropServices;
using System.Text;
using Squill.AotProbe.InformixOdbc;

// usage: Squill.AotProbe.InformixOdbc sdo "<odbc connection string>" "<sql>"   (System.Data.Odbc over the driver manager)
//        Squill.AotProbe.InformixOdbc raw "<CLI connection string>" "<sql>"     (own P/Invoke straight into db2cli64.dll, no driver manager, no registry)
try
{
    if (args.Length != 3)
    {
        Console.WriteLine("usage: Squill.AotProbe.InformixOdbc sdo|raw <connection string> <sql>");
        return 2;
    }

    if (args[0] == "sdo")
        Sdo(args[1], args[2]);
    else
        Raw.Run(args[1], args[2]);
    Console.WriteLine("OK");
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine(ex);
    return 1;
}

static void Sdo(string connectionString, string sql)
{
    using var connection = new OdbcConnection(connectionString);
    connection.Open();
    Console.WriteLine("server " + connection.ServerVersion + " driver " + connection.Driver);
    using var command = new OdbcCommand(sql, connection);
    using var reader = command.ExecuteReader();
    for (var i = 0; i < reader.FieldCount; i++)
        Console.WriteLine($"  col {reader.GetName(i)} {reader.GetDataTypeName(i)} {reader.GetFieldType(i)}");
    while (reader.Read())
    {
        var cells = new string[reader.FieldCount];
        for (var i = 0; i < cells.Length; i++)
            cells[i] = reader.IsDBNull(i) ? "NULL" : reader.GetValue(i).ToString() ?? "";
        Console.WriteLine("  " + string.Join(" | ", cells));
    }
}
