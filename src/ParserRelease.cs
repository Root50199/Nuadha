using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace Nuadha;

internal static class ParserRelease
{
    const string Repo="Root50199/Airgetlam-Releases";
    internal const string LinuxDigest="7c322d2fa20ef51955e39194928177918655f8f3a2d3df4efd691a3483a019a0";
    internal const string WindowsDigest="f47a56c21bf579b4995e09f965c25dd420efa4f89713a0e10f71781be57b738c";
    const string Tag="v0.1.33";
    internal const string Page="https://github.com/"+Repo+"/releases/tag/"+Tag;
    private static readonly HttpClient Client=new(){MaxResponseContentBufferSize=80*1024*1024};

    internal static async Task<(string File,string Digest)?> GeneralSeed(Action<string, double?>? report = null)
    {
        report?.Invoke("Checking the general database release...", null);
        const string name="general.sqlite";
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var url=$"https://github.com/{Repo}/releases/download/{Tag}/";
        var sums=await Client.GetStringAsync(url+"SHA256SUMS",timeout.Token);
        var line=sums.Split('\n').Select(x=>x.Trim()).SingleOrDefault(x=>x.EndsWith("  "+name,StringComparison.Ordinal));
        if(line==null)return null;
        var digest=line.Split(' ')[0].ToLowerInvariant();
        if(digest.Length!=64 || !digest.All(Uri.IsHexDigit))throw new InvalidDataException("Invalid general database checksum.");
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Nuadha","releases",Tag);
        Directory.CreateDirectory(folder);
        var file=Path.Combine(folder,name);
        async Task<bool> Valid(string path){
            report?.Invoke("Verifying general database...", null);
            using var stream=File.OpenRead(path);
            var header=new byte[72];
            await stream.ReadExactlyAsync(header,timeout.Token);
            stream.Position=0;
            return header.AsSpan(0,16).SequenceEqual("SQLite format 3\0"u8)
                && System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(68))==1095520327
                && Convert.ToHexStringLower(await SHA256.HashDataAsync(stream,timeout.Token))==digest;
        }
        if(File.Exists(file)&&new FileInfo(file).Length>=72&&await Valid(file))return(file,digest);
        var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            report?.Invoke("Starting general database download...", null);
            using var response=await Client.GetAsync(url+name,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            response.EnsureSuccessStatusCode();
            await using(var input = await response.Content.ReadAsStreamAsync(timeout.Token))
            await using(var dest = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                var size = response.Content.Headers.ContentLength;
                var buffer = new byte[131072];
                long received = 0, nextUpdate = 0;
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(), timeout.Token)) > 0)
                {
                    await dest.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
                    received += read;
                    if (Environment.TickCount64 < nextUpdate && received != size) continue;
                    nextUpdate = Environment.TickCount64 + 100;
                    var text = $"Downloading general database  {received / 1048576d:F1} MiB";
                    if (size is > 0)
                        report?.Invoke($"{text} of {size.Value / 1048576d:F1} MiB", 100d * received / size.Value);
                    else report?.Invoke(text, null);
                }
            }
            if(!await Valid(tmp))throw new InvalidDataException("General database verification failed.");
            File.Move(tmp,file,true);
            return(file,digest);
        } finally { File.Delete(tmp); }
    }

    internal static async Task<string> Fetch(bool linux)
    {
        var name=linux?"airgetlam":"airgetlam.exe";
        var expected=linux?LinuxDigest:WindowsDigest;
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Nuadha","releases",Tag,linux?"linux":"windows");
        Directory.CreateDirectory(folder);
        var file=Path.Combine(folder,name);
        async Task<bool> Valid(string path){
            using var stream=File.OpenRead(path);
            return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream))==expected;
        }
        if(!File.Exists(file)||!await Valid(file)){
            var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4));
                using var response=await Client.GetAsync($"https://github.com/{Repo}/releases/download/{Tag}/{name}",timeout.Token);
                {
                    response.EnsureSuccessStatusCode();
                    await using var dest=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write);
                    await response.Content.CopyToAsync(dest,timeout.Token);
                }
                if(!await Valid(tmp))throw new InvalidDataException("Airgetlam download failed verification. Installation stopped.");
                File.Move(tmp,file,true);
            } finally {File.Delete(tmp);}
        }
        await File.WriteAllTextAsync(Path.Combine(folder,"SHA256SUMS"),expected+"  "+name+"\n");
        return file;
    }
}
