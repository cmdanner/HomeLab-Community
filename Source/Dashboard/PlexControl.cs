using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;
using System.Text.RegularExpressions;

class PlexControlSettings {
 public string Host="",Key="",Pin="";
 public bool Valid { get { IPAddress ip;return IPAddress.TryParse(Host,out ip)&&ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&Hex(Key)&&Hex(Pin); } }
 internal static bool Hex(string s){return s!=null&&Regex.IsMatch(s,@"\A[0-9a-fA-F]{64}\z");}
}
class PlexControlReply {
 public bool ok,healthy,running,watchdog;
 public string message="",lastAction="";
 public int failures;
}
static class PlexControlClient {
 internal static readonly string[] Actions={"status","start","restart","force-restart","watchdog-on","watchdog-off"};
 internal static async Task<PlexControlReply> Send(PlexControlSettings cfg,string action){
  if(cfg==null||!cfg.Valid||!Actions.Contains(action))throw new ArgumentException("Invalid control configuration");
  using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false}){
   handler.ServerCertificateCustomValidationCallback=(req,cert,chain,errors)=>{
    if(cert==null||DateTime.Now<cert.NotBefore||DateTime.Now>cert.NotAfter)return false;
    using(var sha=SHA256.Create())return String.Equals(BitConverter.ToString(sha.ComputeHash(cert.RawData)).Replace("-",""),cfg.Pin,StringComparison.OrdinalIgnoreCase);
   };
   using(var h=new HttpClient(handler)){
    h.Timeout=TimeSpan.FromSeconds(action=="status"?12:100);
    h.DefaultRequestHeaders.Add("X-Control-Key",cfg.Key);
    var uri=new UriBuilder("https",cfg.Host,8447,action).Uri;
    using(var req=new HttpRequestMessage(action=="status"?HttpMethod.Get:HttpMethod.Post,uri))
    using(var resp=await h.SendAsync(req)){
     if(!resp.IsSuccessStatusCode)throw new ApplicationException("Control agent HTTP "+(int)resp.StatusCode);
     var raw=await resp.Content.ReadAsStringAsync();
     var r=new JavaScriptSerializer{MaxJsonLength=32768}.Deserialize<PlexControlReply>(raw);
     if(r==null)throw new ApplicationException("Invalid control response");
     return r;
    }
   }
  }
 }
 internal static void Tests(){
  var key=new string('a',64);var pin=new string('B',64);var reply=new JavaScriptSerializer().Deserialize<PlexControlReply>("{\"ok\":true,\"healthy\":true,\"running\":true,\"watchdog\":true,\"failures\":3}");if(!reply.ok||!reply.healthy||!reply.running||!reply.watchdog||reply.failures!=3)throw new Exception("Control response parser");
  if(!new PlexControlSettings{Host="10.42.0.10",Key=key,Pin=pin}.Valid||new PlexControlSettings{Host="10.42.0.10/path",Key=key,Pin=pin}.Valid||new PlexControlSettings{Host="10.42.0.10",Key=key,Pin="abcd"}.Valid||Actions.Contains("execute"))throw new Exception("Control validation");
 }
}
partial class Lab {
 string ControlPath(){return Path.Combine(Path.GetDirectoryName(path),"plex-control.bin");}
 string PlexControlHost(){Uri u;IPAddress ip;return Uri.TryCreate(cfg[2].Url,UriKind.Absolute,out u)&&IPAddress.TryParse(u.Host,out ip)&&ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork?u.Host:"";}
 PlexControlSettings LoadControl(){
  try{
   var bytes=ProtectedData.Unprotect(File.ReadAllBytes(ControlPath()),null,DataProtectionScope.CurrentUser);
   var s=new JavaScriptSerializer().Deserialize<PlexControlSettings>(Encoding.UTF8.GetString(bytes));
   return s!=null&&s.Valid&&s.Host==PlexControlHost()?s:new PlexControlSettings();
  }catch{return new PlexControlSettings();}
 }
 void SaveControl(PlexControlSettings s){
  Directory.CreateDirectory(Path.GetDirectoryName(ControlPath()));
  var b=ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(s)),null,DataProtectionScope.CurrentUser);
  string tmp=ControlPath()+".tmp";File.WriteAllBytes(tmp,b);
  try{if(File.Exists(ControlPath()))File.Replace(tmp,ControlPath(),null);else File.Move(tmp,ControlPath());}
  finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 bool ControlSetup(){
  string host=PlexControlHost();
  if(host==""){MessageBox.Show("Configure Plex using its LAN IPv4 address before configuring controls.");return false;}
  using(var d=Dialog("Plex control connection")){
   d.ClientSize=new Size(730,320);
   var old=LoadControl();
   Place(d,new Label{Text="Separate HTTPS control agent: "+host+":8447",ForeColor=blue},18,16,694,31);
   Place(d,new Label{Text="Control key (64 hexadecimal characters)",ForeColor=dim},18,55,694,24);
   var key=Place(d,new TextBox{Text=old.Key,UseSystemPasswordChar=true,BackColor=panel,ForeColor=ink},18,80,694,27);
   Place(d,new Label{Text="SHA-256 certificate fingerprint (64 hexadecimal characters)",ForeColor=dim},18,114,694,24);
   var pin=Place(d,new TextBox{Text=old.Pin,BackColor=panel,ForeColor=ink},18,139,694,27);
   Place(d,new Label{Text="Copy both values from the Primary server installer. Never use the Plex token here. The server certificate is pinned; no trust bypass.",ForeColor=dim},18,183,694,48);
   ActionButton(d,"Save",18,256,()=>{
    var v=new PlexControlSettings{Host=host,Key=key.Text.Trim(),Pin=pin.Text.Trim()};
    if(!v.Valid){MessageBox.Show("Both values must be exactly 64 hexadecimal characters.");return;}
    try{SaveControl(v);d.DialogResult=DialogResult.OK;d.Close();}catch{MessageBox.Show("Unable to save control credentials.");}
   });
   ActionButton(d,"Cancel",573,256,()=>d.Close());
   return d.ShowDialog(this)==DialogResult.OK;
  }
 }
 void PlexRecovery(){
  using(var d=Dialog("Plex recovery")){
   d.ClientSize=new Size(730,450);
   var title=Place(d,new Label{Text="PLEX  /  "+HostLabel(2)+" RECOVERY",ForeColor=gold,Font=new Font("Segoe UI",14,FontStyle.Bold)},18,16,694,35);
   var status=Place(d,new Label{Text="Checking control agent...",ForeColor=dim},18,64,694,56);
   var info=Place(d,new Label{Text="",ForeColor=dim},18,126,694,85);
   var hint=Place(d,new Label{Text="Restart attempts a normal shutdown. Force restart may interrupt playback and risks data loss. The watchdog never force-kills Plex.",ForeColor=dim},18,305,694,50);
   var buttons=new Button[4]; bool busy=false,ready=false,watchdog=false;string lastMessage="";
   Action update=()=>{for(int j=0;j<buttons.Length;j++)if(buttons[j]!=null)buttons[j].Enabled=!busy&&ready; if(buttons[3]!=null)buttons[3].Text=watchdog?"Disable watchdog":"Enable watchdog";};
   Func<string,Task> send=async action=>{
    if(busy)return;busy=true;update();var settings=LoadControl();
    if(!settings.Valid){status.Text="Control agent not configured.";info.Text="Select Connection and enter the two values from the installer.";ready=false;busy=false;update();return;}
    status.Text=action=="status"?"Checking control agent...":"Recovery request in progress; please wait...";
    try{
     var r=await PlexControlClient.Send(settings,action);
     if(d.IsDisposed)return;
     ready=true;watchdog=r.watchdog;
     status.ForeColor=r.healthy?mint:gold;
     status.Text=(r.healthy?"PLEX RESPONDING":r.running?"PLEX RUNNING / NOT RESPONDING":"PLEX NOT RUNNING")+"  /  WATCHDOG "+(r.watchdog?"ON":"OFF");
     if(action!="status"||!String.IsNullOrWhiteSpace(r.message))lastMessage=r.message;
     info.Text=(lastMessage??"")+"\r\nLast action: "+(r.lastAction??"-")+"\r\nConsecutive watchdog failures: "+r.failures;
    }catch(Exception ex){
     if(d.IsDisposed)return;ready=false;status.ForeColor=gold;status.Text="Control agent unavailable";
     info.Text=ex is ApplicationException?ex.Message:"Check Primary server, port 8447, certificate fingerprint and control key.";
    }finally{busy=false;if(!d.IsDisposed)update();if(action!="status"){due[2]=DateTime.MinValue;Poll(false);}}
   };
   Action<string> request=async action=>{
    string warning=action=="force-restart"?"Force close Plex and relaunch it? This can interrupt streams and risk data loss.":action=="restart"?"Restart Plex? Active streams will be interrupted.":action=="watchdog-on"?"Enable automatic recovery after three failed checks? It attempts normal restart only, at most once per 30 minutes.":action=="watchdog-off"?"Disable automatic recovery?":"Start Plex if it is not running?";
    if(MessageBox.Show(d,warning,"Confirm Plex recovery",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)await send(action);
   };
   buttons[0]=ActionButton(d,"Start Plex",18,222,()=>request("start"));
   buttons[1]=ActionButton(d,"Restart Plex",177,222,()=>request("restart"));
   buttons[2]=ActionButton(d,"Force restart",337,222,()=>request("force-restart"));
   buttons[3]=ActionButton(d,"Enable watchdog",497,222,()=>request(watchdog?"watchdog-off":"watchdog-on"));
   var connect=ActionButton(d,"Connection",18,386,async ()=>{if(!busy&&ControlSetup())await send("status");});
   ActionButton(d,"Refresh status",177,386,async ()=>await send("status"));
   ActionButton(d,"Close",573,386,()=>d.Close());
   update();
   using(var ticker=new System.Windows.Forms.Timer{Interval=15000}){
    ticker.Tick+=async (sender,e)=>{if(!busy&&LoadControl().Valid)await send("status");};
    d.Shown+=async (sender,e)=>{await send("status");if(!d.IsDisposed)ticker.Start();};
    d.FormClosing+=(sender,e)=>{if(busy){e.Cancel=true;MessageBox.Show(d,"Wait for the current control request to finish.");}};
    d.ShowDialog(this);ticker.Stop();
   }
  }
 }
}
