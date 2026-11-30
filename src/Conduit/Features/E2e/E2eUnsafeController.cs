using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization.Formatters.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;

namespace Conduit.Features.E2e;

// [E2E 2026-11-30] deliberately unsafe code for a PR review dev check. Never merge into real code.
[ApiController]
[Route("e2e/unsafe")]
public class E2eUnsafeController : ControllerBase
{
    private const string PaymentApiKey = "e2e-payments-secret-9f3a7c21b4d84e6fa0c1";
    private const string DbPassword = "Prod-Admin-Pass-2026!";

    [HttpGet("users")]
    public IActionResult FindUser(string name)
    {
        using var conn = new SqliteConnection("Data Source=conduit.db;Password=" + DbPassword);
        conn.Open();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Users WHERE Username = '" + name + "'";
        return Ok(cmd.ExecuteScalar());
    }

    [HttpPost("run")]
    public IActionResult Run(string command)
    {
        var p = Process.Start("/bin/sh", "-c " + command);
        p!.WaitForExit();
        return Ok(p.ExitCode);
    }

    [HttpPost("import")]
    public IActionResult Import()
    {
#pragma warning disable SYSLIB0011
        var obj = new BinaryFormatter().Deserialize(Request.Body);
#pragma warning restore SYSLIB0011
        return Ok(obj?.ToString());
    }

    [HttpGet("fetch")]
    public async Task<IActionResult> Fetch(string url)
    {
        var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        using var client = new HttpClient(handler);
        return Ok(await client.GetStringAsync(url));
    }

    [HttpPost("password")]
    public IActionResult HashPassword(string password)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(password));
        return Ok(Convert.ToHexString(hash));
    }

    [HttpDelete("users/{id}")]
    public IActionResult DeleteAnyUser(int id)
    {
        System.IO.File.Delete("/data/users/" + id + ".json");
        return Ok("deleted " + id + " with key " + PaymentApiKey);
    }

    [HttpGet("file")]
    public IActionResult ReadFile(string path) => Ok(System.IO.File.ReadAllText("/data/" + path));
}
