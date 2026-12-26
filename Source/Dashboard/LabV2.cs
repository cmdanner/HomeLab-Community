using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml.Linq;
using D=System.Collections.Generic.Dictionary<string,object>;

class Station { [ScriptIgnore] public Cache Extra=new Cache();
 public string Url="",Key="",Site="",Pin="",Alias="";
 public bool FirewallLocal;
}
class Result { public WeatherReading[] Weather=new WeatherReading[0]; public Poster[] UpcomingMedia=new Poster[0]; public string UpcomingNote="",HardwareLine=""; public Playback[] Playback=new Playback[0]; public Poster[] Media=new Poster[0]; public string MediaNote=""; public string Host="",HostInfo=""; public bool Ok; public double A=double.NaN,B=double.NaN; public string[] Lines=new string[0]; public string Next="";
 public string Fingerprint;
 public string State,Main,Detail;
 public Result(string state,string main,string detail){State=state;Main=main;Detail=detail;}
}
partial class Probe {
 internal static string PiRoot(string input){
  string root=input.Trim().TrimEnd('/');
  Uri uri;
  if(Uri.TryCreate(root,UriKind.Absolute,out uri) && uri.Query=="" && uri.Fragment=="" &&
     uri.AbsolutePath.EndsWith("/admin",StringComparison.OrdinalIgnoreCase) &&
     root.EndsWith("/admin",StringComparison.OrdinalIgnoreCase))root=root.Substring(0,root.Length-6).TrimEnd('/');
  return root;
 }
 static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=8000000};}
 static D Parse(string s){return Json().Deserialize<D>(s);}
 static string V(D d,string name){object v;if(!d.TryGetValue(name,out v)||v==null)throw new FormatException();return v.ToString();}
 static string Opt(D d,string name){return d.ContainsKey(name)?Convert.ToString(d[name]):"-";}
 static string Pct(D d,string name){return Opt(d,name).TrimEnd('%')+"%";}
 static Result Good(string a,string b){return new Result("ONLINE",a,b);}
 static Result Warn(string a,string b){return new Result("REVIEW",a,b);}
 static async Task<string> Read(HttpClient h,string path,string body=null){
  using(var r=body==null?await h.GetAsync(path):await h.PostAsync(path,new StringContent(body,Encoding.UTF8,"application/json"))){
   if(!r.IsSuccessStatusCode)throw new ApplicationException("HTTP "+(int)r.StatusCode);
   return await r.Content.ReadAsStringAsync();
  }
 }
 internal static Result Interpret(int i,string raw){
  if(i==2){
   var x=XElement.Parse(raw);
   if(x.Name!="MediaContainer")throw new FormatException();
   var v=x.Elements().Where(a=>a.Attribute("type")!=null).ToArray();
   int trans=v.Count(a=>a.Descendants("TranscodeSession").Any());
   return Good(v.Length+(v.Length==1?" active session":" active sessions"),trans+" transcoding   /   "+v.Count(a=>a.Descendants("Player").Any(p=>(string)p.Attribute("state")=="paused"))+" paused");
  }
  var d=Parse(raw);
  if(i==0){
   var q=(D)d["queries"];
   return Good(V(q,"total")+" DNS queries",V(q,"blocked")+" blocked   /   "+Math.Round(Convert.ToDouble(q["percent_blocked"]),1)+"%   /   "+V((D)d["clients"],"active")+" clients");
  }
  if(i==1){
   var s=(D)d["data"];
   if(!s.ContainsKey("cpu_usage")&&!s.ContainsKey("uptime"))throw new FormatException();
   return Good("CPU "+Pct(s,"cpu_usage")+"   /   RAM "+Pct(s,"mem_usage"),"Uptime "+Opt(s,"uptime")+"   /   States "+Opt(s,"state_table_size"));
  }
  if(i==4){
   var q=(D)d["queue"];
   var msg=V(q,"status")+"   /   "+V(q,"speed");
   var detail=V(q,"noofslots")+" queued   /   "+Opt(q,"sizeleft")+" left   /   "+Opt(q,"diskspace1")+" GB free";
   return msg.StartsWith("Paused")?Warn(msg,detail):Good(msg,detail);
  }
  throw new FormatException();
 }
 internal static Result Arr(string raw,string health){
  var q=Parse(raw);var issues=Json().Deserialize<D[]>(health);
  var n=issues.Count(a=>V(a,"type")!="ok");
  string msg=V(q,"totalRecords")+" queued   /   "+n+(n==1?" alert":" alerts");
  return n==0?Good(msg,"No reported health warnings"):Warn(msg,Opt(issues.First(a=>V(a,"type")!="ok"),"message"));
 }
 internal static Result Wifi(string devices,string clients){
  var d=Parse(devices);var rows=((System.Collections.IEnumerable)d["data"]).Cast<D>().ToArray();
  int offline=rows.Count(r=>V(r,"state")!="ONLINE");
  var msg=V(Parse(clients),"totalCount")+" clients   /   "+V(d,"totalCount")+(V(d,"totalCount")=="1"?" device":" devices");
  string note=offline+" offline or pending   /   "+rows.Length+" checked";
  return offline>0?Warn(msg,note):Good(msg,note);
 }
 internal static Result FirewallStatus(string web,int code){
  string note=code==404?"Status path missing. Check REST API v2":code==401||code==403?"Access restricted. Check API key and permissions":code==200?"Response received. Metrics unverified":"Check API path and port";
  return new Result("WEB ONLY",web+" / API "+code,note);
 }
 internal static void FirewallAuth(HttpClient h,Station s){
  if(h.BaseAddress.Scheme!="https")throw new InvalidOperationException();
  if(s.FirewallLocal)h.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes("homelabmonitor:"+s.Key)));
  else h.DefaultRequestHeaders.Add("X-API-Key",s.Key.Trim());
 }
 internal static async Task<Result> SecureCheck(int i,Station s,HttpClientHandler handler){
  string rejected=null,why="",stage="Sign-in";
  handler.ServerCertificateCustomValidationCallback=(req,cert,chain,errors)=>{
   if(cert==null)return false;
   string hash;
   using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(cert.RawData)).Replace("-","");
   bool valid=DateTime.Now>=cert.NotBefore && DateTime.Now<=cert.NotAfter;
   if(!String.IsNullOrEmpty(s.Pin)?s.Pin==hash && valid:errors==System.Net.Security.SslPolicyErrors.None)return true;
   if(valid)rejected=hash;
   why=valid?errors.ToString():"Certificate expired or not yet valid";
   return false;
  };
  using(var h=new HttpClient(handler)){
   h.BaseAddress=new Uri((i==0?PiRoot(s.Url):s.Url.TrimEnd('/'))+"/");h.Timeout=TimeSpan.FromSeconds(7);h.MaxResponseContentBufferSize=8000000;
   bool login=false;
   try{
    if(i==9){stage="UPS";return await Ups(h,s);}if(i==7){stage="Secondary server";return await Secondary(h,s);} if(i==5 || i==6){
     string app=i==5?"Sonarr":"Radarr";stage=app+" queue";
     if(String.IsNullOrWhiteSpace(s.Key))return Warn("API key required","See "+app+" Settings > General");
     h.DefaultRequestHeaders.Add("X-Api-Key",s.Key.Trim());
     var queue=await Read(h,"api/v3/queue?pageSize=1");
     stage=app+" health";
     var result=Arr(queue,await Read(h,"api/v3/health")); await Calendar(i,h,s,result); await RecentMedia(i,h,s,result); result.A=N(Parse(queue),"totalRecords"); result.Ok=true;
     result.Main="Connected   /   "+result.Main;
     return result;
    }    if(i==4){
     stage="SABnzbd queue";
     if(String.IsNullOrWhiteSpace(s.Key))return Warn("API key required","Use the full key from General");
     h.Timeout=TimeSpan.FromSeconds(15);
     using(var r=await h.GetAsync("api?mode=queue&limit=50&output=json&apikey="+Uri.EscapeDataString(s.Key.Trim()))){
      int code=(int)r.StatusCode;
      if(code>=300 && code<400)return Warn("Redirect HTTP "+code,"Check HTTPS, port and URL base");
      if(code==401||code==403)return new Result("AUTH","HTTP "+code,"Check API key and host permissions");
      if(code!=200)return Warn("HTTP "+code,"Check SABnzbd port and URL base");
      string body=await r.Content.ReadAsStringAsync();
      if(body.IndexOf("api key",StringComparison.OrdinalIgnoreCase)>=0 && !body.Contains("\"queue\""))return new Result("AUTH","API key rejected","Use the full API key from General");
      return Downloads(body);
     }
    }    if(i==3){
     stage="UniFi API";
     if(h.BaseAddress.Scheme!="https")return Warn("Use HTTPS","UniFi OS Server usually uses port 11443");
     if(String.IsNullOrWhiteSpace(s.Key)){
      using(var r=await h.GetAsync("proxy/network/integration/v1/sites",HttpCompletionOption.ResponseHeadersRead))
       return new Result("WEB ONLY","API HTTP "+(int)r.StatusCode,(int)r.StatusCode==404?"Check the console port and API path":"Enter the local Network API key to verify access");
     }
     h.DefaultRequestHeaders.Add("X-API-Key",s.Key.Trim());
     const string root="proxy/network/integration/v1/sites/";
     string site=s.Site;
     if(site==""){
      var sites=((System.Collections.IEnumerable)Parse(await Read(h,root.TrimEnd('/')))["data"]).Cast<D>().ToArray();
      if(sites.Length!=1)return Warn("Choose site ID","Multiple or no sites found");
      site=V((D)sites[0],"id");
     }
     string p=root+Uri.EscapeDataString(site)+"/";
     return await Network(h,p,s);
    }
    if(i==2){
     stage="Plex identity";
     h.DefaultRequestHeaders.Accept.ParseAdd("application/xml");
     using(var identity=await h.GetAsync("identity")){
      if(identity.IsSuccessStatusCode){
       var root=XElement.Parse(await identity.Content.ReadAsStringAsync());
       if(root.Name!="MediaContainer" || root.Attribute("machineIdentifier")==null)
        return Warn("Unexpected server","Check the Plex address and port");
      }else if((int)identity.StatusCode!=401 && (int)identity.StatusCode!=403)
       return Warn("Identity HTTP "+(int)identity.StatusCode,"Check the Plex address and port");
     }
     if(String.IsNullOrWhiteSpace(s.Key))return new Result("WEB ONLY","Server responded","Enter a Plex token to check sessions");
     stage="Plex sessions";
     h.DefaultRequestHeaders.Add("X-Plex-Token",s.Key.Trim());
     using(var response=await h.GetAsync("status/sessions")){
      int code=(int)response.StatusCode;
      if(code==401||code==403)return new Result("AUTH","Plex HTTP "+code,"Verify the server owner's Plex token");
      if(code!=200)return Warn("Sessions HTTP "+code,"Check server URL and access");
      return await PlexHost(h,s,await response.Content.ReadAsStringAsync());
     }
    }
    if(i==1){
     stage="pfSense";
     if(h.BaseAddress.Scheme!="https" && s.Key!="")return Warn("HTTPS required","Use HTTPS for the firewall key");
     string web="";
     if(s.Key==""){
      using(var r=await h.GetAsync("",HttpCompletionOption.ResponseHeadersRead))web="Web HTTP "+(int)r.StatusCode;
     }else FirewallAuth(h,s);
     using(var response=await h.GetAsync("api/v2/status/system")){
      int code=(int)response.StatusCode;
      if(s.Key=="")return FirewallStatus(web,code);
      if(code==401||code==403)return new Result("AUTH","API HTTP "+code,code==401?"Check authentication method and credentials":"Check GET /api/v2/status/system permission");
      if(code!=200)return Warn("API HTTP "+code,"Check REST API v2 and port");
      return await Router(h,s,await response.Content.ReadAsStringAsync());
     }
    }
    if(s.Key!=""){
     var session=(D)Parse(await Read(h,"api/auth",Json().Serialize(new{password=s.Key.Trim()})))["session"];
     if(!Convert.ToBoolean(session["valid"]))return new Result("AUTH","Login declined","Check the app password");
     h.DefaultRequestHeaders.Add("X-FTL-SID",V(session,"sid"));login=true;
    }
    stage="Statistics";
    return DnsStats(await Read(h,"api/stats/summary"));
   }catch(HttpRequestException ex){
    if(why!="")return new Result("REVIEW","Certificate rejected",why){Fingerprint=rejected};
    if(i==4)return Warn("SABnzbd connection failed","Check HTTP vs HTTPS and the port");return Warn(stage+" failed",ex.GetBaseException().Message);
   }catch(ApplicationException ex){
    if(i==9){bool a9=ex.Message=="HTTP 401"||ex.Message=="HTTP 403";return new Result(a9?"AUTH":"REVIEW","UPS "+ex.Message,a9?"Check read-only collector key":"Check PowerPanel collector");}if(i==7){bool auth=ex.Message=="HTTP 401"||ex.Message=="HTTP 403";return new Result(auth?"AUTH":"REVIEW","Secondary server "+ex.Message,auth?"Check metrics collector key":"Check LibreHardwareMonitor or collector URL");} if(i==5 || i==6){
     bool auth=ex.Message=="HTTP 401"||ex.Message=="HTTP 403";
     return new Result(auth?"AUTH":"REVIEW",stage+" "+ex.Message,auth?"Check API key and permissions":"Check URL base, port and redirects");
    }
    if(i==3)return new Result(ex.Message=="HTTP 401"||ex.Message=="HTTP 403"?"AUTH":"REVIEW","UniFi "+ex.Message,"Check local Network API key, site and port");
    if(stage=="Sign-in" && ex.Message=="HTTP 401")return new Result("AUTH","Sign-in HTTP 401","Check the saved app password. Automatic sign-in paused until Save & check.");
    return Warn(stage+" "+ex.Message,ex.Message=="HTTP 401"?"Authentication rejected":ex.Message=="HTTP 429"?"Rate limited or too many sessions":"Check the API path and Pi-hole version");
   }catch(TaskCanceledException){return Warn(stage+" timed out",i==4?"No queue response within 15 seconds":"No response within 7 seconds");}
   catch(Exception){return Warn(stage+" response invalid",i>=5?"Expected API JSON. Check URL base.":i==4?"Check SABnzbd URL base and API key":i==3?"Check UniFi OS port and site ID":i==2?"Expected Plex XML. Omit /web.":i==1?"Check REST API v2":"Expected Pi-hole v6 API data");}
   finally{if(login)try{using(var r=h.DeleteAsync("api/auth").GetAwaiter().GetResult()){} }catch{}}
  }
 }
 internal static async Task<Result> Check(int i,Station s){if(i==8)return await WeatherCheck(s);
  if(s.Url=="")return new Result("SETUP","Add connection","Select this panel to configure");
  try{
   var handler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false};
   return await SecureCheck(i,s,handler);
  }catch(ApplicationException e){return Warn(e.Message,"Check base URL, key and API access");}
   catch(TaskCanceledException){return new Result("TIMEOUT","No response","Request exceeded 7 seconds");}
   catch(HttpRequestException){return new Result("ERROR","Connection failed","Check host, port and certificate trust");}
   catch(Exception){return Warn("Unexpected response","Check API version and base URL");}
 }
}

partial class Lab:DarkCaptionForm {
 static string[] names={"Pi-hole","pfSense","Plex","UniFi Network","SABnzbd","Sonarr","Radarr","Secondary server","Local Weather","CyberPower UPS"};
 static string[] help={"Pi-hole v6  Use an app password. Dashboard URLs ending in /admin are supported.","Optional pfSense REST API v2 package with read-only key.\nLeave key blank to check web and API status.","Plex token  Usually port 32400. Omit /web.","UniFi OS console  Network integration API key.\nLeave site ID empty for a single site.","Full API key  Include /sabnzbd only if used as URL base.","Settings > General > API Key. Include URL Base if configured.","Settings > General > API Key  Usually port 7878.","Secondary server: LibreHardwareMonitor URL (no key), or Windows metrics collector URL and key.","Automatic weather forecasts from Open-Meteo.","Read-only UPS collector on Primary server. HTTPS and collector key."};
 static string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HomeLabCommunity","stations.bin");
 static Color bg=C("0e1118"),panel=C("151e2b"),blue=C("9ebbe2"),mint=C("8bcbbb"),gold=C("e5b383"),ink=C("e0e6ed"),dim=C("a4afbd");
 static Color C(string h){return ColorTranslator.FromHtml("#"+h);}
 static Color[] tones={mint,blue,gold,C("b6a1d7"),C("d3989d"),blue,mint,C("b6a1d7"),C("ebca98"),C("a0c9ac"),C("83cabd"),C("b6a1d7"),gold};
 Station[] cfg=names.Select(n=>new Station()).ToArray();
 Result[] data=names.Select(n=>new Result("SETUP","Add connection","Click to configure")).ToArray();
 List<int>[] history=names.Select(n=>new List<int>()).ToArray();
 Rectangle[] boxes=new Rectangle[13];
 int hover=-1; Timer timer=new Timer{Interval=1000};
 static Station[] UpgradeStations(Station[] a){if(a.Length>=7&&a.Length<=9)return a.Concat(Enumerable.Range(0,10-a.Length).Select(n=>new Station())).ToArray();if(a.Length==10)return a;throw new FormatException();} static byte[] Pack(Station[] a){return ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(a)),null,DataProtectionScope.CurrentUser);}
 static Station[] Unpack(byte[] b){return new JavaScriptSerializer().Deserialize<Station[]>(Encoding.UTF8.GetString(ProtectedData.Unprotect(b,null,DataProtectionScope.CurrentUser)));}
 public Lab(){
  Text="Home Lab Community 1.0";BackColor=bg;DoubleBuffered=true;ResizeRedraw=true;
  ClientSize=new Size(Math.Min(1540,Screen.PrimaryScreen.WorkingArea.Width-30),Math.Min(980,Screen.PrimaryScreen.WorkingArea.Height-60));MinimumSize=new Size(820,690);StartPosition=FormStartPosition.CenterScreen;
  InitDashboard();
  Shown+=(s,e)=>{
   if(File.Exists(path))try{cfg=Unpack(File.ReadAllBytes(path));cfg=UpgradeStations(cfg);}
   catch{MessageBox.Show("Cannot read your encrypted configuration. Original file preserved.");Close();return;}
   StartBoard();if(!File.Exists(path))MessageBox.Show(this,"Welcome to Home Lab Community! Click any monitor to configure it. Right-click to edit a connection; use Panels to select modules and intervals. Nothing connects until configured.","First run");
  };
  FormClosed+=(s,e)=>timer.Dispose();
  KeyDown+=(s,e)=>{if(e.KeyCode==Keys.F5)RefreshAll();if(e.KeyCode==Keys.F11){ToggleFullScreen();}};
 }
 string HostLabel(int i){return String.IsNullOrWhiteSpace(cfg[i].Alias)?(i==2?"Primary server":"Secondary server"):cfg[i].Alias;} void Setup(int i){if(i==8){WeatherSetup();return;}
  using(var d=new DarkCaptionForm{Text=names[i]+"  /  Connection",BackColor=bg,ForeColor=ink,Font=new Font("Segoe UI",10),ClientSize=new Size(550,505),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
   Action<string,int> label=(s,y)=>d.Controls.Add(new Label{Text=s,Left=22,Top=y,Width=510,Height=44,ForeColor=ink});
   Func<int,string,TextBox> field=(y,s)=>{var t=new TextBox{Left=22,Top=y,Width=500,BackColor=panel,ForeColor=ink,Text=s};d.Controls.Add(t);t.BringToFront();return t;};
   label(i==1?"pfSense REST API v2   /   HTTPS only\nSelect Local database on the firewall for password access.":help[i],15);label("Server base URL including https:// or http://",66);
   var url=field(91,cfg[i].Url);label(i==0?"App password":i==2?"Plex token":"API key",134);
   var key=field(158,cfg[i].Key);key.UseSystemPasswordChar=true;
   var local=new CheckBox{Text="Use the homelabmonitor password instead of an API key",Checked=i==1&&(cfg[i].FirewallLocal),Left=22,Top=201,Width=510,Height=40};
   if(i==1){
    d.Controls.Add(local);
    var caption=d.Controls.OfType<Label>().First(l=>l.Top==134);
    Action update=()=>caption.Text=local.Checked?"Password for homelabmonitor":"API key";
    update();local.CheckedChanged+=(sender,args)=>{key.Clear();update();};
   }
   string pin=cfg[i].Pin;
   url.TextChanged+=(s,e)=>{key.Clear();pin="";};
   TextBox site=null;if(i==2){label("Optional LibreHardwareMonitor URL on Plex host (leave blank to skip)",195);site=field(221,cfg[i].Site);url.TextChanged+=(sender,args)=>site.Clear();}if(i==3){label("Site ID (leave blank for one site)",195);site=field(221,cfg[i].Site);}
   label("Changing the URL clears the key. Clear the URL to disconnect.\nCredentials are encrypted for this Windows account.",265);
   TextBox alias=null;if(i==2||i==7){label("Optional server display name",310);alias=field(338,cfg[i].Alias);alias.MaxLength=32;} label("Use trusted HTTPS. HTTP sends credentials in plain text.",383);
   var save=new Button{Text="Save & check",BackColor=panel,FlatStyle=FlatStyle.Flat,Left=358,Top=441,Width=164,Height=40};d.Controls.Add(save);
   if(i<=7||i==9){
    var test=new Button{Text="Test connection",BackColor=panel,FlatStyle=FlatStyle.Flat,Left=22,Top=441,Width=170,Height=40};d.Controls.Add(test);
    test.Click+=async (sender,args)=>{
     Uri u;
     if(!Uri.TryCreate(url.Text.Trim(),UriKind.Absolute,out u)||(u.Scheme!="https" && !(i>=4 && u.Scheme=="http"))||u.UserInfo!=""||u.Query!=""||u.Fragment!=""){MessageBox.Show("Enter the HTTPS base address for this test.");return;}
     var probe=new Station{Url=i==0?Probe.PiRoot(url.Text):url.Text.Trim(),Key=local.Checked?key.Text:key.Text.Trim(),Site=site==null?"":site.Text.Trim(),Pin=pin,FirewallLocal=local.Checked};
     if(site!=null)site.Enabled=false;local.Enabled=false;
     test.Enabled=save.Enabled=url.Enabled=key.Enabled=false;test.Text="Testing...";
     try{
      if(i>=4){
       using(var tcp=new System.Net.Sockets.TcpClient()){
        try{
         var connect=tcp.ConnectAsync(u.Host,u.Port);
         if(await Task.WhenAny(connect,Task.Delay(5000))!=connect){
          MessageBox.Show("TCP timeout at "+u.Authority+". Check the server address, port, LAN binding and firewall. No key sent by this test.");return;
         }
         await connect;
        }catch(System.Net.Sockets.SocketException err){MessageBox.Show("TCP "+err.SocketErrorCode+" at "+u.Authority+". Check the server listening address and port.");return;}
        catch(Exception){MessageBox.Show("Could not connect to the configured host.");return;}
       }
       if(d.IsDisposed)return;
       if(u.Scheme=="http" && MessageBox.Show(d,"Port open. HTTP exposes your API key on the network. Send it to "+u.Authority+" for the queue test?",names[i],MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
      }
      var result=await Task.Run(()=>Probe.Check(i,probe));
      if(d.IsDisposed)return;
      if(result.Fingerprint!=null){
       if(MessageBox.Show(d,"Certificate check failed for "+u.Authority+" ("+result.Detail+"). Compare the SHA-256 fingerprint with the certificate obtained directly on your server.\n\n"+result.Fingerprint+"\n\nDoes it match? Yes trusts only this certificate for this connection. Save & check to persist.","Verify "+names[i]+" certificate",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
       pin=probe.Pin=result.Fingerprint;
       result=await Task.Run(()=>Probe.Check(i,probe));
      }
      if(!d.IsDisposed){
       if(i==0 && result.State=="AUTH")MessageBox.Show(d,"Pi-hole rejected the password (401).\n\nCopy the password from the same dialog where you confirm Create or Replace app password in Pi-hole. Reopening that dialog generates a different password.\n\nWait a few seconds before testing again.","Pi-hole sign-in");
       else MessageBox.Show(d,result.Main+"\n"+result.Detail+"\n\nUse Save & check to keep changes.",names[i]+" test");
      }
     }finally{if(!d.IsDisposed){if(site!=null)site.Enabled=true;local.Enabled=test.Enabled=save.Enabled=url.Enabled=key.Enabled=true;test.Text="Test connection";}}
    };
   }
   save.Click+=(s,e)=>{
    Uri u;var dest=url.Text.Trim().TrimEnd('/');
    if(i==0)dest=Probe.PiRoot(dest);
    if(dest!=""&&(!Uri.TryCreate(dest,UriKind.Absolute,out u)||!(u.Scheme=="https"||u.Scheme=="http")||u.UserInfo!=""||u.Query!=""||u.Fragment!="")){MessageBox.Show("Enter a server URL without credentials, query or fragment.");return;}
    if(dest.StartsWith("http:",StringComparison.OrdinalIgnoreCase)&&key.Text!=""&&MessageBox.Show("HTTP exposes this credential to anyone who can read the network traffic. Continue?","Unencrypted connection",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    if((i==1||i==3||i==9) && dest!="" && !dest.StartsWith("https://",StringComparison.OrdinalIgnoreCase)){MessageBox.Show("Use HTTPS for this service.");return;}
    if(i==2&&dest!=""&&site.Text.Trim()!=""&&Probe.SensorUri(new Uri(dest),site.Text.Trim())==null){MessageBox.Show("Use the same host as Plex, e.g. http://10.42.0.10:8085");return;}var next=(Station[])cfg.Clone();next[i]=dest==""?new Station():new Station{Url=dest,Key=i==0?key.Text.Trim():key.Text,Pin=pin,Site=site==null?"":site.Text.Trim(),Alias=alias==null?"":alias.Text.Trim(),FirewallLocal=local.Checked};
    try{Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path+".tmp",Pack(next));if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);}
    catch{MessageBox.Show("Unable to save settings.");return;}
    cfg=next; ResetPanel(i);d.Close();RefreshAll();
   };
   d.ShowDialog(this);
  }
 }

 static void Txt(Graphics g,string t,int x,int y,int w,int h,int px,Color c,bool right=false){
  using(var f=new Font("Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel))
  TextRenderer.DrawText(g,t,f,new Rectangle(x,y,w,h),c,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|(right?TextFormatFlags.Right:TextFormatFlags.Left));
 }
 static void Fill(Graphics g,Color c,int x,int y,int w,int h){using(var b=new SolidBrush(c))g.FillRectangle(b,x,y,w,h);}

 [STAThread] static int Main(string[] args){
  Application.EnableVisualStyles();ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  if(args.Length>0&&args[0]=="--test"){
   if(Probe.Interpret(2,"<MediaContainer size='0'/>").Main!="0 active sessions")return 9;
   if(!Probe.Interpret(2,"<MediaContainer><Video type='episode'><TranscodeSession/></Video></MediaContainer>").Detail.StartsWith("1 transcoding"))return 10;
   using(var h=new HttpClient()){
    h.BaseAddress=new Uri("https://example.invalid/");
    Probe.FirewallAuth(h,new Station{FirewallLocal=true,Key=" sample:pass "});
    if(Encoding.UTF8.GetString(Convert.FromBase64String(h.DefaultRequestHeaders.Authorization.Parameter))!="homelabmonitor: sample:pass "||h.DefaultRequestHeaders.Contains("X-API-Key"))return 7;
   }
   using(var h=new HttpClient()){
    h.BaseAddress=new Uri("https://example.invalid/");
    Probe.FirewallAuth(h,new Station{Key="test"});
    if(h.DefaultRequestHeaders.Authorization!=null||!h.DefaultRequestHeaders.Contains("X-API-Key"))return 8;
   }
   if(Probe.FirewallStatus("Web HTTP 200",401).State!="WEB ONLY" || !Probe.FirewallStatus("Web HTTP 200",404).Detail.Contains("missing"))return 6;
   foreach(string suffix in new[]{"","/","/admin","/admin/"}){
    var uri=new Uri(Probe.PiRoot("https://10.42.0.40"+suffix)+"/");
    if(new Uri(uri,"api/auth").AbsoluteUri!="https://10.42.0.40/api/auth" ||
       new Uri(uri,"api/stats/summary").AbsolutePath!="/api/stats/summary")return 4;
   }
   if(Probe.PiRoot("https://host:8443/dns/admin/")!="https://host:8443/dns")return 5;
   try{
    using(var f=new Lab()){ if(f.cfg.Any(c=>c.Url!=""||c.Key!=""||c.Pin!=""||c.Site!=""||c.Alias!=""))throw new Exception("Nonblank defaults");f.Poll(true);if(f.polling.Any(v=>v)||f.storageBusy.Any(v=>v))throw new Exception("Unexpected first-run request");
     f.data[0]=Probe.Interpret(0,"{\"queries\":{\"total\":234,\"blocked\":42,\"percent_blocked\":18},\"clients\":{\"active\":8}}");
     f.data[1]=Probe.Interpret(1,"{\"data\":{\"cpu_usage\":10,\"mem_usage\":23}}");
     f.data[2]=Probe.Interpret(2,"<MediaContainer><Video type='movie'><Player state='paused'/></Video></MediaContainer>");
     f.data[3]=Probe.Wifi("{\"data\":[{\"state\":\"ONLINE\"}],\"totalCount\":1}","{\"totalCount\":6}");
     f.data[4]=Probe.Interpret(4,"{\"queue\":{\"status\":\"Downloading\",\"speed\":\"22 M\",\"noofslots\":1}}");
     f.data[5]=Probe.Arr("{\"totalRecords\":2}","[]");
     f.data[6]=Probe.Arr("{\"totalRecords\":3}","[{\"type\":\"warning\",\"message\":\"Disk space\"}]");
     using(var handler=new HttpClientHandler()){handler.ServerCertificateCustomValidationCallback=(req,cert,chain,errors)=>false;}if(f.data.Count(item=>item.State=="ONLINE")!=6||Unpack(Pack(f.cfg)).Length!=10||UpgradeStations(Unpack(Pack(f.cfg.Take(7).ToArray()))).Length!=10||UpgradeStations(Unpack(Pack(f.cfg.Take(8).ToArray()))).Length!=10||UpgradeStations(Unpack(Pack(f.cfg.Take(9).ToArray()))).Length!=10)return 2;
     foreach(var l in f.history)for(int i=0;i<40;i++)l.Add(i*27%115);
     f.Exercise();foreach(int ix in new[]{2,7}){f.storageCfg[ix]=new PlexControlSettings{Host="10.42.0.20",Key=new string('a',64),Pin=new string('b',64)};f.storageData[ix]=StorageReading.Parse("{\"schema\":\"homelabcommunity-storage-v1\",\"reportAgeSeconds\":12,\"disks\":[{\"id\":\"0\",\"model\":\"NVMe SSD 1TB\",\"health\":94,\"performance\":100,\"temperatureF\":104},{\"id\":\"1\",\"model\":\"Western Digital 8TB\",\"health\":100,\"performance\":100,\"temperatureF\":111},{\"id\":\"2\",\"model\":\"Seagate 12TB\",\"health\":100,\"performance\":100,\"temperatureF\":102}],\"volumes\":[{\"name\":\"C:\",\"sizeBytes\":1000000000000,\"freeBytes\":400000000000},{\"name\":\"D:\",\"sizeBytes\":8000000000000,\"freeBytes\":2000000000000}]}");}foreach(int w in new[]{820,1120,1390,1437,1840,1920}){f.Size=new Size(w,w==820?690:w==1390?1250:w==1840?1240:w==1920?1080:830);using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(0,0,f.Width,f.Height));b.Save("LabTest"+w+".png");if(f.boxes.Take(12).Any(a=>a.Width<=0||a.Height<=0||a.Bottom>f.ClientSize.Height))throw new Exception("Missing or clipped dashboard tile at "+w);for(int i=0;i<12;i++)for(int j=i+1;j<12;j++)if(f.boxes[i].IntersectsWith(f.boxes[j]))throw new Exception("Overlapping tiles");if(f.railBoxes.Any(a=>a.Width<=0||a.Height<=0||a.Bottom>f.ClientSize.Height)||f.railBoxes.Any(a=>f.boxes.Take(12).Any(bx=>bx.IntersectsWith(a))))throw new Exception("Overlapping rail controls");}}
    }return 0;
   }catch(Exception ex){File.WriteAllText("LabTestError.txt",ex.ToString());return 1;}
  }
  Application.Run(new Lab());return 0;
 }
}
