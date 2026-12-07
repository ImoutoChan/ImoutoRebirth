using System.Security.Cryptography;

namespace ImoutoRebirth.Tori.Services;

public static class PostgresInstaller
{
    public const int MajorVersion = 19;
    private const string Sha256 = "7B9342695C0394047A047855AFCE6DF80E7873CDB6592B4200B21F2A4701E925";

    public static string Release => $"{MajorVersion}.0-3";

    private static readonly VerifiedInstaller Installer = new(
        new Uri($"https://get.enterprisedb.com/postgresql/postgresql-{Release}-windows-x64.exe"),
        HashAlgorithmName.SHA256,
        Sha256);

    public static Task Verify(Stream file) => Installer.Verify(file);

    public static async Task Install(int port, string pass)
    {
        var code = await Installer.Run([
            "--mode", "unattended",
            "--unattendedmodeui", "none",
            "--enable-components", "server,commandlinetools",
            "--serverport", port.ToString(),
            "--superpassword", pass
        ]);

        if (code != 0)
            throw new InvalidOperationException($"PostgreSQL installer exited with code {code}");
    }
}
