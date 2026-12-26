using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Collections.Generic;

class StorageDisk {
 public string id="",model="",description="";
 public double? health,performance,temperatureF;
}
class StorageVolume {
 public string name=""; public double sizeBytes,freeBytes;
 public bool Valid {get{return sizeBytes>0&&freeBytes>=0&&freeBytes<=sizeBytes;}}
 public double FreePercent {get{return Valid?100*freeBytes/sizeBytes:double.NaN;}}
}
class StorageReading {
 public string schema="",reportUtc="";
 public double reportAgeSeconds=-1;
 public StorageDisk[] disks=new StorageDisk[0];
 public StorageVolume[] volumes=new StorageVolume[0];
 public bool Stale {get{return reportAgeSeconds<0||reportAgeSeconds>900;}}
 public int HealthWarnings {get{return disks.Count(d=>d.health.HasValue&&d.health.Value<100);}}
 public int LowSpace {get{return volumes.Count(v=>v.Valid&&v.FreePercent<10);}}
 public int Hot {get{return disks.Count(d=>d.temperatureF.HasValue&&d.temperatureF.Value>=131);}}
 public int UnknownHealth {get{return disks.Count(d=>!d.health.HasValue);}}
 public bool Review {get{return !Stale&&(HealthWarnings+LowSpace+Hot+UnknownHealth>0);}}
 internal static StorageReading Parse(string json){
  var r=new JavaScriptSerializer{MaxJsonLength=1048576}.Deserialize<StorageReading>(json);
  if(r==null||r.schema!="homelabcommunity-storage-v1"||r.disks==null||r.disks.Length==0||r.disks.Length>512||r.volumes==null||r.volumes.Length>512||r.disks.Any(d=>d==null)||r.volumes.Any(v=>v==null)||double.IsNaN(r.reportAgeSeconds)||double.IsInfinity(r.reportAgeSeconds))throw new FormatException("Invalid storage report");
  foreach(var d in r.disks){if(d.health<0||d.health>100)d.health=null;if(d.performance<0||d.performance>100)d.performance=null;if(d.temperatureF< -40||d.temperatureF>300)d.temperatureF=null;}
  return r;
 }
 public static string Num(double? n,string suffix){return n.HasValue?n.Value.ToString("0.#")+suffix:"--";}
 public string Summary(){
  if(Stale)return "DISKS / STALE XML";
  var health=disks.Where(d=>d.health.HasValue).Select(d=>d.health.Value).ToArray();
  var temps=disks.Where(d=>d.temperatureF.HasValue).Select(d=>d.temperatureF.Value).ToArray();
  return "DISKS "+disks.Length+" / min "+Num(health.Length==0?(double?)null:health.Min(),"%")+" / max "+Num(temps.Length==0?(double?)null:temps.Max()," \u00b0F")+(Review?" / REVIEW":"");
 }
 public string Details(){
  var lines=new List<string>{Summary(),"Hard Disk Sentinel report: "+reportUtc,"Report age: "+Math.Round(reportAgeSeconds/60,1)+" minutes"+(Stale?" (STALE - do not rely on these readings)":""),"","PHYSICAL DISKS — Sentinel health and performance"};
  foreach(var d in disks){lines.Add("Disk "+d.id+"   "+d.model);lines.Add("Health "+Num(d.health,"%")+"   /   Performance "+Num(d.performance,"%")+"   /   "+Num(d.temperatureF," \u00b0F")+(d.health.HasValue&&d.health.Value<100?"   REVIEW":""));if(!String.IsNullOrWhiteSpace(d.description))lines.Add(d.description);lines.Add("");}
  lines.Add("LOCAL FIXED VOLUMES — free space");
  foreach(var v in volumes.Where(v=>v.Valid))lines.Add(v.name+"   "+(v.freeBytes/1073741824).ToString("0.#")+" GiB free / "+(v.sizeBytes/1073741824).ToString("0.#")+" GiB   /   "+v.FreePercent.ToString("0.#")+"% free"+(v.FreePercent<10?"   LOW SPACE":""));
  lines.Add("");lines.Add("Dashboard review thresholds: Sentinel health below 100%, unavailable health, volume free space below 10%, or drive temperature at/above 131 \u00b0F (advisory, not a drive-specific limit). XML older than 15 minutes is stale.");
  return String.Join("\r\n",lines);
 }
 internal static void Tests(){
  var r=Parse("{\"schema\":\"homelabcommunity-storage-v1\",\"reportAgeSeconds\":12,\"disks\":[{\"id\":\"0\",\"health\":98,\"temperatureF\":104},{\"id\":\"1\",\"health\":100,\"temperatureF\":130}],\"volumes\":[{\"name\":\"C:\",\"sizeBytes\":100,\"freeBytes\":5}]}");
  if(!r.Review||r.HealthWarnings!=1||r.LowSpace!=1||!r.Summary().Contains("98%")||!r.Details().Contains("LOW SPACE"))throw new Exception("Storage report test");
  r.reportAgeSeconds=1000;if(!r.Stale||r.Review||!r.Summary().Contains("STALE"))throw new Exception("Storage stale test");
 }
}
partial class Lab {
 static string[] PanelNames {get{return names.Concat(new[]{"Primary server Storage","Secondary server Storage"}).ToArray();}}
 string StorageState(int i){
  if(!StorageConfigured(i))return "SETUP";
  if(storageData[i]==null)return storageBusy[i]&&String.IsNullOrEmpty(storageNote[i])?"CHECK":"REVIEW";
  return storageData[i].Stale||storageData[i].Review?"REVIEW":"ONLINE";
 }
 int PanelOnline(){return data.Count(d=>d.State=="ONLINE")+new[]{2,7}.Count(i=>StorageState(i)=="ONLINE");}
 int PanelUnset(){return data.Count(d=>d.State=="SETUP")+new[]{2,7}.Count(i=>StorageState(i)=="SETUP");}
 static string StorageNumber(double n){return (n/1099511627776d).ToString("0.##")+" TiB";}
 void StoragePanel(Graphics g,int i,int x,int y,int w,int h,Color accent){
  string state=StorageState(i);
  string clock=storageBusy[i]?"Checking":storageDue[i]==DateTime.MinValue?"":Math.Max(0,Math.Ceiling((storageDue[i]-DateTime.UtcNow).TotalSeconds))+"s";
  Color status=state=="ONLINE"?mint:state=="SETUP"?dim:gold;
  Txt(g,HostLabel(i)+" STORAGE",x,y+4,w-100,23,17,accent);
  Txt(g,state+"  "+clock,x+w-100,y+4,100,23,13,status,true);
  var r=storageData[i];
  if(r==null||r.Stale){
   Txt(g,!StorageConfigured(i)?"Add storage connection":r!=null?"Stale Sentinel report":storageBusy[i]?"Checking storage collector":"Storage unavailable",x,y+30,w,26,20,ink);
   Txt(g,!StorageConfigured(i)?"Click to configure separately":r!=null?"XML older than 15 min":storageNote[i]??"Waiting for first report",x,y+58,w,21,14,dim);
   return;
  }
  var vols=r.volumes.Where(v=>v.Valid).ToArray();
  var health=r.disks.Where(d=>d.health.HasValue).Select(d=>d.health.Value).ToArray();
  var temps=r.disks.Where(d=>d.temperatureF.HasValue).Select(d=>d.temperatureF.Value).ToArray();
  string summary=r.disks.Length+" disks  /  min "+StorageReading.Num(health.Length==0?(double?)null:health.Min(),"%")+"  /  max "+StorageReading.Num(temps.Length==0?(double?)null:temps.Max()," °F");
  Txt(g,summary,x,y+25,w,22,18,ink);
  string capacity=vols.Length==0?"Capacity unavailable":StorageNumber(vols.Sum(v=>v.freeBytes))+" free / "+StorageNumber(vols.Sum(v=>v.sizeBytes))+" total";
  Txt(g,capacity+(r.LowSpace>0?"  /  "+r.LowSpace+" low space":""),x,y+46,w,18,14,r.LowSpace>0?gold:dim);
  if(h<87)return;
  int top=y+65,available=h-65-3, pitch=17; bool headers=available>=35; int offset=headers?16:0;
  int split=w>=450?w*59/100:w;
  int rows=Math.Max(0,(available-offset)/pitch);
  if(rows==0)return;
  int dw=split-8;
  // Prioritize disks needing review, and lowest free-space volumes.
  var ordered=r.disks.OrderBy(d=>d.health.HasValue?d.health.Value: -1).ThenByDescending(d=>d.temperatureF??-100).ToArray();
  if(headers)Txt(g,"DISKS "+Math.Min(rows,ordered.Length)+"/"+ordered.Length+"  /  HEALTH / PERF / TEMP (F)  >",x,top,dw,16,12,accent);
  if(headers&&split<w)Txt(g,"VOLUMES "+Math.Min(rows,vols.Length)+"/"+vols.Length+" / FREE",x+split,top,w-split,16,12,accent);
  int count=Math.Min(rows,ordered.Length); 
  for(int j=0;j<count;j++){
   var d=ordered[j];int yy=top+offset+j*pitch;
   Color col=d.health.HasValue&&d.health.Value==100?mint:gold;
   int metric=dw>=245?145:110;
   int nameWidth=Math.Max(30,dw-metric);
   Fill(g,C("101722"),x,yy,dw,pitch-2);
   if(d.health.HasValue)Fill(g,Color.FromArgb(65,col),x,yy+pitch-4,(int)(nameWidth*d.health.Value/100),2);
   Txt(g,"#"+d.id+" "+d.model,x+2,yy,nameWidth-3,pitch-2,12,ink);
   string values=(headers?"":"H ")+StorageReading.Num(d.health,"%")+" / "+(headers?"":"P ")+StorageReading.Num(d.performance,"%")+" / "+StorageReading.Num(d.temperatureF,"°F");
   Txt(g,values,x+nameWidth,yy,dw-nameWidth,pitch-2,12,col,true);
  }
  if(split<w){
   var sorted=vols.OrderBy(v=>v.FreePercent).ToArray();int vx=x+split,vw=w-split;
   for(int j=0;j<Math.Min(rows,sorted.Length);j++){
    var v=sorted[j];int yy=top+offset+j*pitch;Color col=v.FreePercent<10?gold:accent;
    Fill(g,C("101722"),vx,yy,vw,pitch-2);Fill(g,Color.FromArgb(85,col),vx,yy+pitch-4,(int)(vw*v.FreePercent/100),2);
    Txt(g,v.name+"  "+StorageNumber(v.freeBytes),vx+2,yy,Math.Max(1,vw-46),pitch-2,12,ink);
    Txt(g,v.FreePercent.ToString("0")+"%",vx+vw-46,yy,46,pitch-2,12,col,true);
   }
  }
 }
 readonly PlexControlSettings[] storageCfg=new PlexControlSettings[10];
 readonly StorageReading[] storageData=new StorageReading[10];
 readonly DateTime[] storageDue=new DateTime[10];
 readonly bool[] storageBusy=new bool[10],storageWarned=new bool[10];
 readonly string[] storageNote=new string[10];
 string StoragePath(int i){return Path.Combine(Path.GetDirectoryName(path),"storage-"+i+".bin");}
 void LoadStorage(){
  foreach(int i in new[]{2,7})try{
   var raw=ProtectedData.Unprotect(File.ReadAllBytes(StoragePath(i)),null,DataProtectionScope.CurrentUser);
   var s=new JavaScriptSerializer().Deserialize<PlexControlSettings>(Encoding.UTF8.GetString(raw));
   if(s!=null&&s.Valid)storageCfg[i]=s;
  }catch{}
 }
 bool StorageConfigured(int i){return storageCfg[i]!=null&&storageCfg[i].Valid;}
 string StorageSummary(int i){if(!StorageConfigured(i))return "";if(storageData[i]!=null)return storageData[i].Summary();return !String.IsNullOrEmpty(storageNote[i])?"DISKS / UNAVAILABLE":"DISKS / CHECKING";}
 Color StorageColor(int i){var r=storageData[i];return StorageConfigured(i)&&(r==null||r.Stale||r.Review)?gold:mint;}
 void PollStorage(bool force){
  foreach(int i in new[]{2,7})if(StorageConfigured(i)&&!storageBusy[i]&&(force||DateTime.UtcNow>=storageDue[i]))FetchStorage(i,storageCfg[i]);
 }
 async void FetchStorage(int i,PlexControlSettings cfg0){
  storageBusy[i]=true;
  StorageReading r=null;string err="";
  try{
   using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false}){
    handler.ServerCertificateCustomValidationCallback=(req,cert,chain,errors)=>{
     if(cert==null||DateTime.Now<cert.NotBefore||DateTime.Now>cert.NotAfter)return false;
     using(var sha=SHA256.Create())return String.Equals(BitConverter.ToString(sha.ComputeHash(cert.RawData)).Replace("-",""),cfg0.Pin,StringComparison.OrdinalIgnoreCase);
    };
    using(var h=new HttpClient(handler)){h.Timeout=TimeSpan.FromSeconds(9);h.MaxResponseContentBufferSize=1048576;h.DefaultRequestHeaders.Add("X-Api-Key",cfg0.Key);
     using(var response=await h.GetAsync(new UriBuilder("https",cfg0.Host,8449,"storage").Uri)){
      if(!response.IsSuccessStatusCode)throw new ApplicationException("Storage HTTP "+(int)response.StatusCode);
      r=StorageReading.Parse(await response.Content.ReadAsStringAsync());
     }
    }
   }
  }catch(ApplicationException e){err=e.Message;}catch{err="Check storage collector, port 8449, certificate fingerprint and API key.";}
  storageBusy[i]=false;
  if(IsDisposed||storageCfg[i]!=cfg0)return;
  storageData[i]=r;storageNote[i]=err;storageDue[i]=DateTime.UtcNow.AddSeconds(seconds[i==2?10:11]);
  bool warn=r!=null&&!r.Stale&&r.Review;
  if(warn&&!storageWarned[i]){
   string msg=names[i]+" storage needs review";events.Insert(0,DateTime.Now.ToString("MMM dd HH:mm:ss")+"   "+msg);if(events.Count>100)events.RemoveAt(100);
   if(popup)tray.ShowBalloonTip(5000,"Home Lab Community",msg,ToolTipIcon.Warning);
   if(sound)System.Media.SystemSounds.Exclamation.Play();
  }
  if(r!=null&&!r.Stale)storageWarned[i]=warn;
  Invalidate();
 }
 bool StorageSetup(int i){
  using(var d=Dialog(HostLabel(i)+" / Storage connection")){
   d.ClientSize=new Size(730,350);var old=storageCfg[i]??new PlexControlSettings();
   Uri u;string suggested=Uri.TryCreate(cfg[i].Url,UriKind.Absolute,out u)?u.Host:"";
   Place(d,new Label{Text="Read-only HTTPS storage collector (port 8449)",ForeColor=blue},18,15,694,26);
   Place(d,new Label{Text="Server LAN IPv4 (no port)",ForeColor=dim},18,48,694,24);
   var host=Place(d,new TextBox{Text=old.Host!=""?old.Host:suggested,BackColor=panel,ForeColor=ink},18,73,694,27);
   Place(d,new Label{Text="Storage API key (64 hexadecimal characters)",ForeColor=dim},18,106,694,24);
   var key=Place(d,new TextBox{Text=old.Key,UseSystemPasswordChar=true,BackColor=panel,ForeColor=ink},18,131,694,27);
   Place(d,new Label{Text="SHA-256 certificate fingerprint (64 hex characters)",ForeColor=dim},18,164,694,24);
   var pin=Place(d,new TextBox{Text=old.Pin,BackColor=panel,ForeColor=ink},18,189,694,27);
   Place(d,new Label{Text="Use the values from that server's Storage Health installer. Clear the host to disconnect. Credentials are encrypted for this Windows account.",ForeColor=dim},18,229,694,52);
   ActionButton(d,"Save & check",18,299,()=>{
    var s=new PlexControlSettings{Host=host.Text.Trim(),Key=key.Text.Trim(),Pin=pin.Text.Trim()};
    if(s.Host==""){try{if(File.Exists(StoragePath(i)))File.Delete(StoragePath(i));storageCfg[i]=null;storageData[i]=null;storageNote[i]="";storageWarned[i]=false;Invalidate();d.DialogResult=DialogResult.OK;}catch{MessageBox.Show("Unable to remove storage settings.");}return;}
    IPAddress address;bool valid=s.Valid&&IPAddress.TryParse(s.Host,out address);if(valid){address=IPAddress.Parse(s.Host);var b=address.GetAddressBytes();valid=b.Length==4&&(b[0]==10||(b[0]==172&&b[1]>=16&&b[1]<=31)||(b[0]==192&&b[1]==168));}
    if(!valid){MessageBox.Show("Enter a private LAN IPv4 address and both 64-character values.");return;}
    try{Directory.CreateDirectory(Path.GetDirectoryName(StoragePath(i)));var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(s)),null,DataProtectionScope.CurrentUser);var tmp=StoragePath(i)+".tmp";File.WriteAllBytes(tmp,bytes);try{if(File.Exists(StoragePath(i)))File.Replace(tmp,StoragePath(i),null);else File.Move(tmp,StoragePath(i));}finally{if(File.Exists(tmp))File.Delete(tmp);}storageCfg[i]=s;storageData[i]=null;storageWarned[i]=false;storageNote[i]="";storageDue[i]=DateTime.MinValue;PollStorage(true);d.DialogResult=DialogResult.OK;}catch{MessageBox.Show("Storage settings could not be saved.");}
   });
   ActionButton(d,"Cancel",573,299,()=>d.Close());return d.ShowDialog(this)==DialogResult.OK;
  }
 }
 void StorageDetails(int i){
  using(var d=Dialog(HostLabel(i)+" / Storage health"))using(var tick=new Timer{Interval=1000}){
   d.ClientSize=new Size(730,590);
   var title=Place(d,new Label{ForeColor=blue},18,13,694,28);
   var body=Place(d,new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=panel,ForeColor=ink,BorderStyle=BorderStyle.None},18,48,694,471);
   Action update=()=>{title.Text=StorageConfigured(i)?StorageSummary(i):"STORAGE HEALTH / NOT CONFIGURED";title.ForeColor=StorageColor(i);string s=!StorageConfigured(i)?"Select Connection and enter the values from the server's Storage Health installer.":storageData[i]!=null?storageData[i].Details():storageNote[i]??"Checking storage collector...";if(body.Text!=s)body.Text=s;};
   ActionButton(d,"Connection",18,541,()=>{StorageSetup(i);update();});
   ActionButton(d,"Refresh",177,541,()=>PollStorage(true));
   ActionButton(d,"Close",573,541,()=>d.Close());
   tick.Tick+=(s,e)=>update();update();tick.Start();d.ShowDialog(this);
  }
 }
}
