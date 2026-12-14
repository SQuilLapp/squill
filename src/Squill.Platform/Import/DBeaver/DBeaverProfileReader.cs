using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Squill.Core;

namespace Squill.Platform.Import.DBeaver;

/// <summary>Turns a DBeaver project export (.dbp) or a data-sources JSON file into SQuilL profile candidates. Never imports passwords.</summary>
public static class DBeaverProfileReader
{
    /// <summary>Reads the connections of a DBeaver export.</summary>
    /// <param name="content">The file content; only this stream is read.</param>
    /// <param name="fileName">Decides the format: ".dbp" is a zip archive, anything else a data-sources JSON file.</param>
    /// <returns>One entry per DBeaver connection, mapped or not.</returns>
    /// <exception cref="DBeaverImportException">The file is not a valid archive or JSON.</exception>
    public static IReadOnlyList<DBeaverImportEntry> Read(Stream content, string fileName)
    {
        List<DBeaverImportEntry> result = [];
        try
        {
            if (fileName.EndsWith(".dbp", StringComparison.OrdinalIgnoreCase))
            {
                using ZipArchive zip = new(content, ZipArchiveMode.Read, leaveOpen: true);
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    if (!IsDataSources(entry.FullName))
                        continue;
                    using Stream s = entry.Open();
                    ReadDocument(s, result);
                }
            }
            else
                ReadDocument(content, result);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException or IOException)
        {
            throw new DBeaverImportException("The file is not a valid DBeaver export: " + e.Message);
        }

        return result;
    }

    // Only these entries are ever opened: credentials-config.json stays unread.
    private static bool IsDataSources(string path)
    {
        string p = path.Replace('\\', '/');
        int slash = p.LastIndexOf('/');
        string name = p[(slash + 1)..];
        string dir = slash < 0 ? "" : p[..slash];
        return (dir == ".dbeaver" || dir.EndsWith("/.dbeaver", StringComparison.Ordinal))
            && name.StartsWith("data-sources", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            && (name.Length == "data-sources.json".Length || name.StartsWith("data-sources-", StringComparison.OrdinalIgnoreCase));
    }

    private static void ReadDocument(Stream s, List<DBeaverImportEntry> result)
    {
        using JsonDocument doc = JsonDocument.Parse(s);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("The root is not an object.");
        if (!doc.RootElement.TryGetProperty("connections", out JsonElement conns) || conns.ValueKind != JsonValueKind.Object)
            return;
        foreach (JsonProperty c in conns.EnumerateObject())
        {
            if (c.Value.ValueKind != JsonValueKind.Object)
            {
                result.Add(new DBeaverImportEntry(c.Name, c.Name, null, [], DBeaverImportCodes.InvalidEntry));
                continue;
            }

            string name = c.Name;
            try
            {
                name = Str(c.Value, "name") ?? c.Name;
                result.Add(Map(c.Name, name, c.Value));
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException)
            {
                result.Add(new DBeaverImportEntry(c.Name, name, null, [], DBeaverImportCodes.InvalidEntry));
            }
        }
    }

    private static DBeaverImportEntry Map(string id, string name, JsonElement c)
    {
        string provider = Str(c, "provider") ?? "";
        string driver = Str(c, "driver") ?? "";
        JsonElement cfg = c.TryGetProperty("configuration", out JsonElement x) && x.ValueKind == JsonValueKind.Object ? x : default;
        string? url = Str(cfg, "url");
        string? database = Str(cfg, "database");

        DatabaseDialect? dialect = null;
        bool maria = false;
        string? file = null;
        bool Has(string s) => driver.Contains(s, StringComparison.OrdinalIgnoreCase);
        switch (provider.ToLowerInvariant())
        {
            case "postgresql": dialect = DatabaseDialect.PostgreSql; break;
            case "mysql": dialect = DatabaseDialect.MySql; maria = Has("mariadb"); break;
            case "sqlserver" or "mssql": dialect = DatabaseDialect.SqlServer; break;
            case "oracle": dialect = DatabaseDialect.Oracle; break;
            case "generic" when Has("sqlite"):
                dialect = DatabaseDialect.Sqlite;
                const string prefix = "jdbc:sqlite:";
                file = !string.IsNullOrEmpty(database) ? database
                    : url is not null && url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? url[prefix.Length..] : null;
                break;
            case "generic" when Has("informix"): dialect = DatabaseDialect.Informix; break;
        }

        if (dialect is null)
            return new DBeaverImportEntry(id, name, null, ["provider:" + provider, "driver:" + driver], DBeaverImportCodes.UnsupportedDriver);

        List<string> notes = [];
        if (Bool(c, "save-password"))
            notes.Add(DBeaverImportCodes.PasswordNotImported);
        if (cfg.ValueKind == JsonValueKind.Object)
        {
            if (cfg.TryGetProperty("bootstrap", out JsonElement boot) && boot.ValueKind == JsonValueKind.Object && boot.EnumerateObject().Any())
                notes.Add(DBeaverImportCodes.BootstrapDropped);
            if (cfg.TryGetProperty("properties", out JsonElement props) && props.ValueKind == JsonValueKind.Object
                && props.EnumerateObject().Any(p => p.Name.Contains("ssl", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("tls", StringComparison.OrdinalIgnoreCase)))
                notes.Add(DBeaverImportCodes.TlsDropped);
        }

        SshTunnelSettings? ssh = null;
        ProxySettings? proxy = null;
        if (cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty("handlers", out JsonElement handlers) && handlers.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty h in handlers.EnumerateObject())
            {
                if (h.Value.ValueKind != JsonValueKind.Object || !Bool(h.Value, "enabled"))
                    continue;
                JsonElement p = h.Value.TryGetProperty("properties", out JsonElement pp) && pp.ValueKind == JsonValueKind.Object ? pp : default;
                if (h.Name == "ssh_tunnel")
                {
                    string? host = Str(p, "host");
                    if (string.IsNullOrEmpty(host))
                    {
                        notes.Add(DBeaverImportCodes.SshIncomplete);
                        continue;
                    }

                    bool key = string.Equals(Str(p, "authType"), "PUBLIC_KEY", StringComparison.OrdinalIgnoreCase);
                    ssh = new SshTunnelSettings(host, Port(p, "port") ?? 22, Str(p, "user") ?? Str(h.Value, "user") ?? "",
                        key ? SshAuthMethod.PrivateKey : SshAuthMethod.Password, key ? Str(p, "keyPath") : null);
                }
                else if (h.Name == "socks_proxy" && Str(p, "socks-host") is { Length: > 0 } sh)
                    proxy = new ProxySettings(ProxyKind.Socks5, sh, Port(p, "socks-port") ?? 1080, Str(p, "socks-username") ?? Str(p, "user"));
                else
                    notes.Add(DBeaverImportCodes.UnknownHandler + ":" + h.Name);
            }
        }

        string? type = Str(cfg, "type") ?? Str(c, "type");
        ConnectionEnvironment env = type?.ToLowerInvariant() switch
        {
            "prod" => ConnectionEnvironment.Production,
            "test" => ConnectionEnvironment.Staging,
            "dev" => ConnectionEnvironment.Development,
            _ => ConnectionEnvironment.None,
        };

        ConnectionProfile profile = new(
            Guid.NewGuid(), name, dialect.Value,
            dialect == DatabaseDialect.Sqlite ? null : Str(cfg, "host"),
            dialect == DatabaseDialect.Sqlite ? null : Port(cfg, "port"),
            dialect == DatabaseDialect.Sqlite ? null : database,
            Str(cfg, "user") ?? Str(c, "user"),
            file, ssh, env, Str(c, "folder"),
            MariaDb: maria, Proxy: proxy, PasswordSource: PasswordSource.Ask);
        return new DBeaverImportEntry(id, name, profile, notes, null);
    }

    private static string? Str(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    private static int? Port(JsonElement e, string key)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(key, out JsonElement v))
            return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n))
            return n;
        return v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out int m) ? m : null;
    }
}
