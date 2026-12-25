using System.Text.RegularExpressions;

namespace Nuadha;

internal sealed class WslCommands(string help)
{
    internal static string BashScript(string script) => script.ReplaceLineEndings("\n");

    internal sealed class RestartRequired : Exception { }

    internal static bool RequiresRestart(int code,string output) =>
        code is 3010 or 1641 || Regex.IsMatch(output.Replace("\0",""),
            @"(?<!no )\b(?:until (?:the |your )?(?:system|computer|pc|machine|windows) is (?:rebooted|restarted)|(?:reboot|restart) (?:is )?required|(?:a )?(?:reboot|restart) is necessary|please (?:restart|reboot) (?:your |the )?(?:computer|machine|system|pc|windows))\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private bool Has(string flag) => Regex.IsMatch(help, @"(?<![\w-])" + Regex.Escape(flag) + @"(?![\w-])");
    public bool CanUpdate => Has("--update");
    public bool CanInstall => Has("--install");
    public bool Web => Has("--web-download");
    public bool InstallerOnly => CanInstall && !CanUpdate && !Has("--exec") && !Has("--set-version");
    public string? Bootstrap(bool retry) => InstallerOnly && Has("--no-distribution")
        ? "--install --no-distribution" + (retry && Web ? " --web-download" : "") : null;
    public string? Debian(bool retry) => CanInstall && Has("--no-launch")
        ? "--install -d Debian --no-launch" + (retry && Web ? " --web-download" : "") : null;
}
