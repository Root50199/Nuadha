using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace Nuadha;

internal sealed record AppEntry(string Id, string Name, string Executable, string Arguments);

internal sealed class Settings
{
    public string? ReaderMac { get; set; }
    public bool ReaderStopped { get; set; }
    public string? PendingSetup { get; set; }
    public bool AutoUpdateApps { get; set; }
    public string RemoteUpdateAddress { get; set; } = "";
    public string RemoteUpdateUser { get; set; } = "";
    public string RemoteAddress { get; set; } = "";
    public string CompanionSource { get; set; } = "default";
    internal const string DefaultProduction = "http://127.0.0.1:8318";
    public string ProductionAddress { get; set; } = DefaultProduction;
    public bool ProductionConfigured { get; set; }
    public AirgetlamProfile? Airgetlam { get; set; }
    public string AirgetlamExportPairing { get; set; } = "";
    public int Port { get; set; } = 43872;
    public string Token { get; set; } = "";
    public string CertificateThumbprint { get; set; } = "";
    public List<AppEntry> Apps { get; set; } = [];
    public bool PartyBuilderCompanionDiscovered { get; set; }
    public bool DamageCompanionDiscovered { get; set; }
    public bool SimulatorCompanionDiscovered { get; set; }
}

internal static class SettingsStore
{
    internal static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuadha");
    private static string PathName => Path.Combine(DirectoryPath, "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    internal static Settings Load()
    {
        Directory.CreateDirectory(DirectoryPath);
        if (File.Exists(PathName))
        {
            var saved = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(PathName));
            var settings = saved.Deserialize<Settings>(Options)
                ?? throw new InvalidDataException("Nuadha settings are empty.");
            if (settings.PendingSetup == null && settings.CompanionSource == "default" &&
                !settings.ProductionConfigured && string.IsNullOrEmpty(settings.RemoteAddress) &&
                !saved.TryGetProperty(nameof(Settings.PendingSetup), out _))
                settings.PendingSetup = "start";
            Validate(settings);
            if (DiscoverPartyBuilderCompanion(settings) | DiscoverSimulatorCompanion(settings) | DiscoverDamageCompanion(settings)) Save(settings);
            return settings;
        }
        var created = new Settings
        {
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            CertificateThumbprint = "pending",
            PendingSetup = "start",
            Apps = LoadInitialApps()
        };
        Validate(created);
        created.CertificateThumbprint = CreateCertificate();
        DiscoverPartyBuilderCompanion(created);
        DiscoverSimulatorCompanion(created);
        DiscoverDamageCompanion(created);
        Save(created);
        return created;
    }

    private static bool DiscoverPartyBuilderCompanion(Settings settings)
    {
        if (settings.PartyBuilderCompanionDiscovered) return false;
        const string executableName = "MabiPartyBuilderCompanion.exe";
        if (settings.Apps.Any(entry => string.Equals(Path.GetFileName(entry.Executable),
            executableName, StringComparison.OrdinalIgnoreCase)))
        {
            settings.PartyBuilderCompanionDiscovered = true;
            return true;
        }

        string executable = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..",
            "Mabi-Content-Party-Builder", "dist", "MabiPartyBuilderCompanion", executableName));
        if (!File.Exists(executable)) return false;
        settings.Apps.Add(new AppEntry(Guid.NewGuid().ToString("N"), "Mabi Party Builder Companion", executable, ""));
        settings.PartyBuilderCompanionDiscovered = true;
        return true;
    }
    private static bool DiscoverDamageCompanion(Settings settings)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "MidirTL", "release", "MidirTL.exe"));
        if (!File.Exists(path)) return false;
        var legacy = settings.Apps.FindIndex(app => Path.GetFileName(app.Executable).Equals("MabiDamage.exe", StringComparison.OrdinalIgnoreCase));
        if (settings.Apps.Any(app => Path.GetFileName(app.Executable).Equals("MidirTL.exe", StringComparison.OrdinalIgnoreCase))) return false;
        if (legacy >= 0)
        {
            var old = settings.Apps[legacy];
            settings.Apps[legacy] = old with { Name = "MidirTL", Executable = path };
        }
        else if (settings.DamageCompanionDiscovered) return false;
        else settings.Apps.Add(new AppEntry(Guid.NewGuid().ToString("N"), "MidirTL", path, ""));
        settings.DamageCompanionDiscovered = true;
        return true;
    }

    private static bool DiscoverSimulatorCompanion(Settings settings)
    {
        if (settings.SimulatorCompanionDiscovered) return false;
        const string executableName = "MabiCharacterSimulator.exe";
        if (!settings.Apps.Any(entry => string.Equals(Path.GetFileName(entry.Executable),
            executableName, StringComparison.OrdinalIgnoreCase)))
        {
            var executable = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..",
                "MabinogiCharacterSimulator", "ui", "release", "MabiCharacterSimulator", executableName));
            if (!File.Exists(executable)) return false;
            settings.Apps.Add(new AppEntry(Guid.NewGuid().ToString("N"), "Mabinogi Character Simulator", executable, ""));
        }
        settings.SimulatorCompanionDiscovered = true;
        return true;
    }

    private static List<AppEntry> LoadInitialApps()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "initial-apps.json");
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<List<AppEntry>>(File.ReadAllText(path), Options)
            ?? throw new InvalidDataException("The initial application list is empty.");
    }

    private static void Validate(Settings settings)
    {
        if (settings.Port is < 1 or > 65535 || settings.Token is null || settings.Token.Length != 64 ||
            !settings.Token.All(Uri.IsHexDigit) || string.IsNullOrWhiteSpace(settings.CertificateThumbprint) ||
            settings.Apps is null || settings.Apps.Any(a => a is null || a.Id == WslAirgetlam.Id || !Guid.TryParse(a.Id, out _) ||
                string.IsNullOrWhiteSpace(a.Name) || string.IsNullOrWhiteSpace(a.Executable) || !Path.IsPathFullyQualified(a.Executable) ||
                !a.Executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || a.Arguments is null) ||
            settings.Apps.Select(a => a.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != settings.Apps.Count ||
            settings.Apps.Select(a => a.Executable).Distinct(StringComparer.OrdinalIgnoreCase).Count() != settings.Apps.Count)
            throw new InvalidDataException("Nuadha settings are invalid.");
    }

    internal static void Save(Settings settings)
    {
        Validate(settings);
        string temporary = PathName + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, PathName, true);
    }

    private static string CreateCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Nuadha", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(10));
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        using var certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx, password),
            password, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet);
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        store.Add(certificate);
        return certificate.Thumbprint;
    }

    internal static X509Certificate2 GetCertificate(Settings settings)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        var matches = store.Certificates.Find(X509FindType.FindByThumbprint, settings.CertificateThumbprint, false);
        var certificate = matches.OfType<X509Certificate2>().FirstOrDefault(c => c.HasPrivateKey)
            ?? throw new InvalidOperationException("Nuadha's TLS certificate is missing from this Windows account.");
        if (certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            throw new InvalidOperationException("Nuadha's TLS certificate has expired.");
        return certificate;
    }
}
