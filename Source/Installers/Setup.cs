using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Windows.Forms;
class Setup {
 [STAThread] static int Main() {
  string dir=Path.Combine(Path.GetTempPath(),"HomeLabCommunitySetup-"+Guid.NewGuid().ToString("N"));
  try {
   Directory.CreateDirectory(dir);
   var asm=Assembly.GetExecutingAssembly();
   Extract(asm,"Install.ps1",Path.Combine(dir,"Install.ps1"));
   if(Array.IndexOf(asm.GetManifestResourceNames(),"HomeLabCommunity.exe")>=0)
    Extract(asm,"HomeLabCommunity.exe",Path.Combine(dir,"HomeLabCommunity.exe"));
   string wrapper=Path.Combine(dir,"Run.ps1");
   File.WriteAllText(wrapper,"$ErrorActionPreference='Stop'\r\ntry { & (Join-Path $PSScriptRoot 'Install.ps1') } catch { Write-Host $_.Exception.Message -ForegroundColor Red; $failed=$true } finally { Write-Host ''; Read-Host 'Press Enter to close setup' | Out-Null }; if($failed){exit 1}\r\n");
   string ps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"System32\WindowsPowerShell\v1.0\powershell.exe");
   var info=new ProcessStartInfo(ps,"-NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File \""+wrapper+"\""){WorkingDirectory=dir,UseShellExecute=true,WindowStyle=ProcessWindowStyle.Normal};
   using(var child=Process.Start(info)){if(child==null)throw new Exception("Unable to start Windows PowerShell.");child.WaitForExit();return child.ExitCode;}
  } catch(Exception ex) {MessageBox.Show(ex.Message,"Home Lab Community Setup",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
  finally {
   // Only known files written in this unique setup folder.
   foreach(string file in new[]{"Run.ps1","Install.ps1","HomeLabCommunity.exe"})try{File.Delete(Path.Combine(dir,file));}catch{}
   try{Directory.Delete(dir,false);}catch{}
  }
 }
 static void Extract(Assembly asm,string resource,string path){
  using(var input=asm.GetManifestResourceStream(resource)){
   if(input==null)throw new Exception("Missing install payload.");
   using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
  }
 }
}