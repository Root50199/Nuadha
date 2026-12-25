$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('NuadhaDelta-'+[guid]::NewGuid().ToString('N'))
$pkg=Join-Path $root 'package'
$dump=Join-Path $root 'dump'
$exe=Join-Path $root 'fake.exe'
$script=Join-Path (Split-Path $PSScriptRoot -Parent) 'scripts/Update-GameDump.ps1'
[IO.Directory]::CreateDirectory($pkg) | Out-Null
try {
    Add-Type -OutputAssembly $exe -OutputType ConsoleApplication -TypeDefinition @'
using System;
using System.IO;
class Patcher {
    static int Main(string[] args) {
        if (Array.IndexOf(args,"--no-merge")<0) return 2;
        var inputs=Directory.GetFiles(args[2],"*.it");
        Array.Sort(inputs);
        int n=0;
        foreach(var file in inputs) {
            string name=Path.GetFileName(file);
            string dir=Path.Combine(args[4],Path.GetFileNameWithoutExtension(file),"data");
            Directory.CreateDirectory(dir);
            foreach(var pair in File.ReadAllLines(file)) {
                if(pair=="FAIL") return 1;
                var parts=pair.Split('=');
                File.WriteAllText(Path.Combine(dir,parts[0]),parts[1]);
            }
            Console.WriteLine("[{0}/{1}] {2}",++n,inputs.Length,name);
        }
        return 0;
    }
}
'@
    function Test-DumpUpdate([int]$count,[string]$expected) {
        $lines=@(& $script -Patcher $exe -PackageDirectory $pkg -DumpLocation $dump -ReportProgress)
        $actual=@($lines | Where-Object { $_ -like 'NUADHA|Extracting|*' }).Count
        if ($count -ne $actual) { throw "Expected $count extracts, got $actual" }
        $data=Join-Path $lines[-1] 'data'
        if ([IO.File]::ReadAllText((Join-Path $data 'a')) -ne $expected) { throw 'Wrong archive precedence' }
        return $data
    }
    $first=Join-Path $pkg 'data_00001.it'
    $last=Join-Path $pkg 'data_00002.it'
    Set-Content -LiteralPath $first -Value 'a=one'
    Set-Content -LiteralPath $last -Value 'a=two','b=old'
    $original=Test-DumpUpdate 2 two
    $null=Test-DumpUpdate 0 two
    Set-Content -LiteralPath $first -Value 'a=new'
    $null=Test-DumpUpdate 1 two
    Set-Content -LiteralPath $last -Value 'c=only'
    $next=Test-DumpUpdate 1 new
    if ((Test-Path "$next\b") -or !(Test-Path "$original\b")) { throw 'Stale file or damaged rollback' }
    [IO.File]::Delete($last)
    $next=Test-DumpUpdate 0 new
    if (Test-Path "$next\c") { throw 'Deleted package still visible' }
    $before=Get-Content "$dump\current.json" -Raw
    Set-Content -LiteralPath $first -Value 'FAIL'
    $failed=$false
    try { $null=Test-DumpUpdate 1 bad } catch { $failed=$_.Exception.Message -like '*did not complete*' }
    if (!$failed -or $before -cne (Get-Content "$dump\current.json" -Raw)) { throw 'Failed update published' }
    'Incremental update checks passed'
} finally {
    [IO.Directory]::Delete($root,$true)
}
