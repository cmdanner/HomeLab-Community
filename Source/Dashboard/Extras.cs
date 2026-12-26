using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Net.Http;
using System.Xml.Linq;
using D=System.Collections.Generic.Dictionary<string,object>;

class HardwareSnapshot {
 public string Temp="Temp -",Banner="",Details="";
}
partial class Probe {
 internal static string NetworkLocation(XElement m){
  string location=Attr(m.Element("Session"),"location").ToLowerInvariant(),local=Attr(m.Element("Player"),"local").ToLowerInvariant(),relay=Attr(m.Element("Player"),"relay").ToLowerInvariant();
  if(relay=="1"||relay=="true")return "RELAY";
  if(location=="lan"||location=="local")return "LAN";
  if(location=="wan"||location=="remote")return "REMOTE";
  if(local=="1"||local=="true")return "LAN";
  if(local=="0"||local=="false")return "REMOTE";
  return "NET --";
 }
 static string SensorId(D node){return Get(node,"SensorId").ToLowerInvariant();}
 static string SensorValue(D node){return Get(node,"Value").Trim();}
 static bool ValidSensor(D node){string value=SensorValue(node);return value!=""&&value!="-"&&value!="--"&&value!="N/A"&&value!="NaN"&&value!="null";}
 static string Kind(D node){var id=SensorId(node).Split('/');return id.Length>1?id[1]:"";}
 static string DeviceId(D node){var id=SensorId(node).Split('/');return id.Length>2?id[1]+"/"+id[2]:"";}
 static bool SensorType(D node,string kind){return SensorId(node).Contains("/"+kind+"/");}
 static bool IsGpu(D node){return Kind(node).Contains("gpu");}
 static bool IsCpu(D node){return Kind(node).Contains("cpu");}
 static bool IsDisk(D node){return new[]{"hdd","ssd","nvme","storage","ata","scsi"}.Any(x=>Kind(node).Contains(x));}
 static bool IsNetwork(D node){return new[]{"nic","network"}.Any(x=>Kind(node).Contains(x));}
 static D Pick(IEnumerable<D> list,string type,params string[] labels){
  var rows=list.Where(x=>SensorType(x,type)&&ValidSensor(x)).ToArray();
  foreach(string label in labels){var f=rows.FirstOrDefault(x=>Get(x,"Text").Equals(label,StringComparison.OrdinalIgnoreCase));if(f!=null)return f;}
  return null;
 }
 static string Value(D node){return node==null?"":SensorValue(node);}
 static string TempValue(D node){
  if(node==null)return "";
  var val=Value(node);if(!val.Contains("\u00b0"))return "";
  var temp=Fahrenheit(val);return temp=="Temp -"? "":temp;
 }
 static string JoinStats(IEnumerable<string> parts){return String.Join("   /   ",parts.Where(x=>!String.IsNullOrEmpty(x)));}
 static string LabelValue(string label,string value){return String.IsNullOrEmpty(value)?"":label+" "+value;}
 static string NiceDevice(string id,D[] all){
  var match=all.FirstOrDefault(x=>Get(x,"HardwareId").TrimStart('/').Equals(id,StringComparison.OrdinalIgnoreCase));
  return match==null?id:Get(match,"Text");
 }
 internal static HardwareSnapshot HardwareStats(string raw){
  var result=new HardwareSnapshot();
  if(String.IsNullOrEmpty(raw))return result;
  var all=Sensors(Parse(raw)).ToArray();
  var rows=all.Where(x=>SensorId(x).StartsWith("/")&&ValidSensor(x)).ToArray();
  result.Temp=CpuTemp(raw);
  var cpu=rows.Where(IsCpu).ToArray();
  var gpu=rows.Where(IsGpu).ToArray();
  var cpuClock=Pick(cpu,"clock","Core Average","CPU Core #1","Core #1","CPU Core");
  var load=Pick(cpu,"load","CPU Total","Total CPU");
  var power=Pick(cpu,"power","CPU Package","Package");
  var ram=Pick(rows.Where(x=>Kind(x).Contains("memory")||Kind(x)=="ram"),"data","Memory Used","Used Memory");
  var ramAvailable=Pick(rows.Where(x=>Kind(x).Contains("memory")||Kind(x)=="ram"),"data","Memory Available","Available Memory");
  var detail=new List<string>();
  string cpuLine=JoinStats(new[]{LabelValue("CPU clock",Value(cpuClock)),LabelValue("CPU load",Value(load)),LabelValue("CPU power",Value(power)),LabelValue("RAM used",Value(ram)),LabelValue("RAM available",Value(ramAvailable))});
  if(cpuLine!="")detail.Add(cpuLine);
  foreach(var g in cpu.Where(x=>SensorType(x,"temperature")).GroupBy(DeviceId)){
   var temps=g.Select(x=>LabelValue(Get(x,"Text"),TempValue(x))).Where(x=>x!="").ToArray();
   if(temps.Length>0)detail.Add(NiceDevice(g.Key,all)+"  /  "+String.Join("   /   ",temps));
  }
  var banner=new List<string>();
  foreach(var g in gpu.GroupBy(DeviceId)){
   var core=Value(Pick(g,"load","GPU Core","GPU Total","GPU 3D","D3D 3D"));
   var temp=TempValue(Pick(g,"temperature","GPU Core","GPU Temperature","GPU Hot Spot"));
   var vram=Value(Pick(g,"load","GPU Memory","D3D Dedicated Memory"));
   var used=Value(Pick(g,"smalldata","GPU Memory Used","GPU Dedicated Memory Used","D3D Dedicated Memory Used"));
   if(used=="")used=Value(Pick(g,"data","GPU Memory Used","GPU Dedicated Memory Used","D3D Dedicated Memory Used"));
   var clock=Value(Pick(g,"clock","GPU Core","GPU Clock"));
   var video=Value(Pick(g,"load","GPU Video Engine","D3D Video Decode","D3D Video Encode"));
   var label="GPU "+(gpu.Select(DeviceId).Distinct().Count()>1?g.Key.Split('/').Last()+" ":"");
   var shortLine=JoinStats(new[]{LabelValue(label.Trim(),core),LabelValue("",temp).Trim(),LabelValue("VRAM",vram!=""?vram:used)});
   if(shortLine!="")banner.Add(shortLine);
   string line=JoinStats(new[]{LabelValue("Core",core),LabelValue("Temp",temp),LabelValue("VRAM",vram),LabelValue("Memory used",used),LabelValue("Clock",clock),LabelValue("Video engine",video)});
   if(line!="")detail.Add(NiceDevice(g.Key,all)+"  /  "+line);
  }
  if(cpuClock!=null)banner.Add(LabelValue("CPU clk",Value(cpuClock)));
  foreach(var g in rows.Where(x=>SensorType(x,"fan")).GroupBy(DeviceId)){
   detail.Add(NiceDevice(g.Key,all)+" fans  /  "+String.Join("   /   ",g.Select(x=>LabelValue(Get(x,"Text"),Value(x)))));
  }
  var fans=rows.Where(x=>SensorType(x,"fan")).ToArray();
  if(fans.Length>0)banner.Add("Fan "+Value(fans[0]));
  foreach(var g in rows.Where(IsDisk).GroupBy(DeviceId)){
   var values=g.Where(x=>SensorType(x,"temperature")||SensorType(x,"load")||SensorType(x,"throughput")||SensorType(x,"data"))
    .Select(x=>LabelValue(Get(x,"Text"),SensorType(x,"temperature")?TempValue(x):Value(x))).Where(x=>x!="").ToArray();
   if(values.Length>0)detail.Add("Disk "+NiceDevice(g.Key,all)+"  /  "+String.Join("   /   ",values));
  }
  foreach(var g in rows.Where(IsNetwork).GroupBy(DeviceId)){
   var speeds=g.Where(x=>SensorType(x,"throughput")).Select(x=>LabelValue(Get(x,"Text"),Value(x))).Where(x=>x!="").ToArray();
   if(speeds.Length>0)detail.Add("Network "+NiceDevice(g.Key,all)+"  /  "+String.Join("   /   ",speeds));
  }
  var diskTemps=rows.Where(IsDisk).Where(x=>SensorType(x,"temperature")).Select(TempValue).Where(x=>x!="").ToArray();
  if(diskTemps.Length>0)banner.Add("Disk "+diskTemps[0]+(diskTemps.Length>1?" +"+(diskTemps.Length-1):""));
  result.Banner=JoinStats(banner);
  result.Details=detail.Count==0?"":String.Join("\r\n",detail);
  return result;
 }
 static async Task<HardwareSnapshot> GetHardware(Uri uri){
  if(uri==null)return new HardwareSnapshot();
  try{
   using(var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false})){
    http.Timeout=TimeSpan.FromSeconds(2);http.MaxResponseContentBufferSize=2000000;
    return HardwareStats(await http.GetStringAsync(uri));
   }
  }catch{return new HardwareSnapshot();}
 }
 internal static Poster[] UpcomingPosters(int i,string raw,DateTime today){
  var found=new Dictionary<int,Poster>();
  foreach(var item in Json().Deserialize<D[]>(raw)){
   bool tv=i==5;
   var series=tv&&item.ContainsKey("series")?item["series"] as D:null;
   int id;
   if(!int.TryParse(Opt(item,tv?"seriesId":"id"),out id)||id<=0)continue;
   string title=tv?(series==null?"":Opt(series,"title")):Opt(item,"title");
   if(String.IsNullOrWhiteSpace(title)||title=="-")continue;
   string episode=tv?"S"+Opt(item,"seasonNumber").PadLeft(2,'0')+"E"+Opt(item,"episodeNumber").PadLeft(2,'0')+"  "+Opt(item,"title"):"";
   foreach(string key in tv?new[]{"airDateUtc"}:new[]{"inCinemas","digitalRelease","physicalRelease"}){
    DateTime date;
    if(!DateTime.TryParse(Opt(item,key),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out date))continue;
    date=tv?date.ToLocalTime():DateTime.SpecifyKind(date.Date,DateTimeKind.Local);
    if(date.Date<today||date.Date>=today.AddDays(14))continue;
    string note=tv?date.ToString("HH:mm")+"  "+episode:key=="inCinemas"?"Theater":key=="digitalRelease"?"Digital":"Disc";
    Poster previous;
    if(found.TryGetValue(id,out previous)&&previous.Date<=date)continue;
    found[id]=new Poster{Title=title,Note=note,Date=date,Path="MediaCover/"+id+"/poster-250.jpg"};
   }
  }
  return found.Values.OrderBy(x=>x.Date).ToArray();
 }
 internal static void ExtrasTests(){
  if(NetworkLocation(XElement.Parse("<Video><Session location='lan'/><Player local='0'/></Video>"))!="LAN"||NetworkLocation(XElement.Parse("<Video><Session location='wan'/></Video>"))!="REMOTE"||NetworkLocation(XElement.Parse("<Video><Player relay='true'/></Video>"))!="RELAY"||NetworkLocation(XElement.Parse("<Video/>"))!="NET --")throw new Exception("Plex location");
  string body="{\"Children\":[{\"SensorId\":\"/intelcpu/0/temperature/1\",\"Text\":\"CPU Package\",\"Value\":\"50 \u00b0C\"},{\"SensorId\":\"/nvidiagpu/0/load/0\",\"Text\":\"GPU Core\",\"Value\":\"30 %\"},{\"SensorId\":\"/nvidiagpu/0/temperature/0\",\"Text\":\"GPU Core\",\"Value\":\"40 \u00b0C\"},{\"SensorId\":\"/hdd/0/temperature/0\",\"Text\":\"Temperature\",\"Value\":\"35 \u00b0C\"},{\"SensorId\":\"/nic/0/throughput/0\",\"Text\":\"Upload Speed\",\"Value\":\"12 KB/s\"}]}";
  var hw=HardwareStats(body);
  if(!hw.Temp.Contains("122")||!hw.Banner.Contains("30 %")||!hw.Banner.Contains("104")||!hw.Details.Contains("95")||!hw.Details.Contains("Upload Speed"))throw new Exception("Hardware expansion");
  var today=new DateTime(2026,12,26);
  var movies=UpcomingPosters(6,"[{\"id\":1,\"title\":\"First\",\"digitalRelease\":\"2026-12-28T00:00:00Z\",\"physicalRelease\":\"2027-01-01T00:00:00Z\"},{\"id\":2,\"title\":\"Past\",\"digitalRelease\":\"2026-12-25T00:00:00Z\"}]",today);
  if(movies.Length!=1||movies[0].Date.Date!=today.AddDays(2)||movies[0].Note!="Digital")throw new Exception("Upcoming movie posters");
  var tv=UpcomingPosters(5,"[{\"seriesId\":3,\"series\":{\"title\":\"Show\"},\"title\":\"Pilot\",\"seasonNumber\":1,\"episodeNumber\":2,\"airDateUtc\":\"2026-12-28T18:00:00Z\"}]",today);
  if(tv.Length!=1||tv[0].Path!="MediaCover/3/poster-250.jpg"||!tv[0].Note.Contains("S01E02"))throw new Exception("Upcoming TV posters");
 }
}
