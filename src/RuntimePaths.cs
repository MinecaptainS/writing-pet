using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

static class RuntimePaths {
    static string FromPath(string name) {
        foreach(var entry in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
            string dir=entry.Trim().Trim('"');
            if(!Path.IsPathRooted(dir)) continue;
            string candidate=Path.Combine(dir,name);
            if(File.Exists(candidate)) return candidate;
            if(name=="codex.exe" && File.Exists(Path.Combine(dir,"codex.cmd"))) {
                string root=Path.Combine(dir,@"node_modules\@openai\codex");
                if(Directory.Exists(root)) {
                    try {
                        var binary=Directory.EnumerateFiles(root,name,SearchOption.AllDirectories).FirstOrDefault();
                        if(binary!=null) return binary;
                    } catch(UnauthorizedAccessException) {}
                }
            }
        }
        return null;
    }
    static string Resolve(string exe,string package,string relative) {
        string found=FromPath(exe);
        if(found!=null) return found;
        string ps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
        var info=new ProcessStartInfo(ps,"-NoProfile -NonInteractive -Command \"Get-AppxPackage -Name '"+package+"' | Sort-Object Version -Descending | Select-Object -ExpandProperty InstallLocation\""){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true};
        using(var p=Process.Start(info)) {
            var output=p.StandardOutput.ReadToEndAsync();
            if(!p.WaitForExit(8000)){p.Kill();throw new TimeoutException();}
            foreach(var line in output.Result.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)) {
                if(!Path.IsPathRooted(line.Trim())) continue;
                string candidate=Path.Combine(line.Trim(),relative);
                if(File.Exists(candidate)) return candidate;
            }
        }
        throw new FileNotFoundException("找不到 "+exe+"。请先安装并重新打开写作助手。");
    }
    public static string Node() {return Resolve("node.exe","OpenAI.CodexPrimaryRuntime*",@"dependencies\node\bin\node.exe");}
    public static string Codex() {return Resolve("codex.exe","OpenAI.Codex",@"app\resources\codex.exe");}
}
