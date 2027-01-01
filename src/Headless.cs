using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IO.Compression;

namespace Nuadha;

public partial class MainWindow
{
    private sealed record CloudSwitch(Guid Id, string Name);
    private static async Task<string> DebianImage(Action<string> report)
    {
        const string file="debian-13-generic-amd64-20261217-2695.raw";
        const string expected="c7cb2190d19945ccc8f2d7ac4714298ac30cc34ed09e73b3aa3b8caa51ea96079c05c4ef52aa183855d93cc186bfc28905c0ed2354d895d805ca542bc15fc904";
        var dir=Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Nuadha","cloud"));
        var path=Path.Combine(dir.FullName,file);
        async Task<bool> Valid(string name)
        {
            report("Verifying Debian 13...");
            await using var f=File.OpenRead(name);
            return f.Length==3221225472L && Convert.ToHexStringLower(await SHA512.HashDataAsync(f))==expected;
        }
        if(File.Exists(path) && await Valid(path)) return path;
        var tmp=path+"."+Guid.NewGuid()+".part";
        try
        {
            using var http=new HttpClient();
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(90));
            var token=timeout.Token;
            report("Downloading Debian 13 (3 GiB)...");
            using var response=await http.GetAsync("https://cloud.debian.org/images/cloud/trixie/20261217-2695/"+file,HttpCompletionOption.ResponseHeadersRead,token);
            response.EnsureSuccessStatusCode();
            await using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true))
            await using(var input=await response.Content.ReadAsStreamAsync(token))
            {
                byte[] buffer=new byte[262144];
                long next=0;
                int n;
                while((n=await input.ReadAsync(buffer,token))>0)
                {
                    if(output.Position+n>3221225472L)throw new InvalidDataException("Unexpected Debian image size.");
                    await output.WriteAsync(buffer.AsMemory(0,n),token);
                    if(Environment.TickCount64>=next){
                        report($"Downloading Debian 13   {output.Position/1048576} / 3072 MiB");
                        next=Environment.TickCount64+250;
                    }
                }
            }
            if(!await Valid(tmp))throw new InvalidDataException("Debian image failed verification. Retry the download.");
            File.Move(tmp,path,true);
            return path;
        }
        finally{File.Delete(tmp);}
    }

    private static async Task<string> InstallHeadless(CloudSwitch network, string? dump, Action<string> report)
    {
        if(!IsAdministrator)throw new InvalidOperationException("Restart Nuadha as administrator.");
        var image=await DebianImage(report);
        report("Downloading and verifying Airgetlam...");
        var parser=await ParserRelease.Fetch(true);
        var db=await ParserRelease.GeneralSeed((text,_)=>report(text)) ?? throw new IOException("The release has no general database.");
        using var input=typeof(MainWindow).Assembly.GetManifestResourceStream("Nuadha.Headless.ps1") ?? throw new IOException("Missing Debian setup script.");
        using var reader=new StreamReader(input);
        using var update=typeof(MainWindow).Assembly.GetManifestResourceStream("Nuadha.UpdateGuest") ?? throw new IOException("Missing update helper.");
        using var content=new MemoryStream();
        await update.CopyToAsync(content);
        var script=(await reader.ReadToEndAsync()).Replace("@UPDATE@",Convert.ToBase64String(content.ToArray())).Replace("@LINUX_DIGEST@",ParserRelease.LinuxDigest);
        var zip=Path.Combine(Path.GetTempPath(),"Nuadha-"+Guid.NewGuid()+".zip");
        try {
            if(dump!=null)
            {
                report("Preparing game tables and English names...");
                await Task.Run(()=>PackTables(dump,zip));
            }
            var start=new ProcessStartInfo(WindowsPowerShell){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true, StandardInputEncoding=new UTF8Encoding(false)
            };
            foreach(var arg in new[]{"-NoProfile","-NonInteractive","-Command",
                "$ErrorActionPreference='Stop';$s=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::ReadLine()));$a=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::ReadLine()))|ConvertFrom-Json; & ([scriptblock]::Create($s)) -SwitchId $a.Id -Image $a.Image -Parser $a.Parser -Database $a.Database -Digest $a.Digest -GameData $a.GameData"})
                start.ArgumentList.Add(arg);
            report("Preparing the Debian disk and starting the VM. First boot can take several minutes.");
            using var proc=Process.Start(start) ?? throw new IOException("Cannot open Windows PowerShell.");
            var errors=proc.StandardError.ReadToEndAsync();
            var output=proc.StandardOutput.ReadToEndAsync();
            await proc.StandardInput.WriteLineAsync(Convert.ToBase64String(Encoding.UTF8.GetBytes(script)));
            await proc.StandardInput.WriteLineAsync(Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new{network.Id,Image=image,Parser=parser,Database=db.File,db.Digest,GameData=dump==null?"":zip})));
            proc.StandardInput.Close();
            await proc.WaitForExitAsync();
            if(proc.ExitCode!=0)throw new IOException((await errors).Trim());
            var address=(await output).Trim();
            await CompanionRouting.VerifyAsync(CompanionRouting.Resolve("production",address,""));
            return address;
        } finally { if(dump!=null) File.Delete(zip); }
    }

    internal static void PackTables(string path,string zip)
    {
        var root=Directory.Exists(Path.Combine(path,"data","db"))?Path.Combine(path,"data"):path;
        if(!Directory.Exists(Path.Combine(root,"db")))throw new IOException("Choose a game dump with a data/db directory.");
        // The parser uses case-sensitive table names on Linux, including race.xml.
        string[] tables=["CharacterCondition","Color","ColorTable","Dungeon_ruin","DungeonDB","DungeonDB2",
            "ErgEnhance/ErgEnhanceClient","ItemDB","itemDB_ETC","ItemDB_MainEquip","itemDB_Script",
            "ItemDB_SubEquip","itemDB_Weapon","ItemNewMetalWare","ItemRarity","ItemUpgradeDB","OptionSet",
            "OptionWeapon","race","SetItemDesc","Skill/SkillInfo","Title"];
        var names=tables.ToDictionary(t=>"db/"+t+".xml",t=>"db/"+t+".xml",StringComparer.OrdinalIgnoreCase);
        var opts=new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=false,AttributesToSkip=FileAttributes.ReparsePoint};
        bool added=false;
        using var archive=ZipFile.Open(zip,ZipArchiveMode.Create);
        foreach(var (dir,pattern) in new[]{("db","*.xml"),("local/xml","*.english.txt")})
        {
            var folder=Path.Combine(root,dir);
            if(!Directory.Exists(folder))continue;
            if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Choose a local game dump.");
            foreach(var file in Directory.EnumerateFiles(folder,pattern,opts))
            {
                var relative=Path.GetRelativePath(root,file).Replace('\\','/');
                archive.CreateEntryFromFile(file,names.GetValueOrDefault(relative,relative),CompressionLevel.Fastest);
                added=true;
            }
        }
        if(!added)throw new IOException("No game tables found.");
    }
}
