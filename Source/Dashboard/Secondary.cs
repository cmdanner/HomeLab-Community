using System;
using System.Linq;
using System.Net.Http;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Globalization;
using D=System.Collections.Generic.Dictionary<string,object>;

partial class Probe {
 static string MetricPercent(double n){return double.IsNaN(n)?"--":n.ToString("0.#",CultureInfo.InvariantCulture)+"%";}
 static double ValidPercent(double n){return n>=0&&n<=100?n:double.NaN;}
 static double SensorPercent(D node){
  if(node==null)return double.NaN;
  string val=Value(node).Trim().TrimEnd('%').Trim().Replace(',','.');
  double n;return double.TryParse(val,NumberStyles.Float,CultureInfo.InvariantCulture,out n)?ValidPercent(n):double.NaN;
 }
 internal static Result SecondaryStats(string raw,bool collector){
  D root=Parse(raw),hardware=root;
  if(collector){
   if(Opt(root,"schema")!="homelabcommunity-secondary-v1")throw new FormatException("Unexpected metrics schema");
   hardware=root.ContainsKey("hardware")?root["hardware"] as D:null;
  }else if(!root.ContainsKey("Children"))throw new FormatException("Expected LibreHardwareMonitor sensor tree");
  var rows=hardware==null?new D[0]:Sensors(hardware).Where(x=>SensorId(x).StartsWith("/")&&ValidSensor(x)).ToArray();
  var hw=hardware==null?new HardwareSnapshot():HardwareStats(Json().Serialize(hardware));
  double cpu=collector?ValidPercent(N(root,"cpuPercent")):double.NaN,ram=collector?ValidPercent(N(root,"ramPercent")):double.NaN;
  if(double.IsNaN(cpu))cpu=SensorPercent(Pick(rows.Where(IsCpu),"load","CPU Total","Total CPU"));
  if(double.IsNaN(ram))ram=SensorPercent(Pick(rows.Where(x=>Kind(x).Contains("memory")||Kind(x)=="ram"),"load","Memory","Memory Load","Physical Memory"));
  var gpu=rows.Where(IsGpu).ToArray();
  var gpuLoad=Value(Pick(gpu,"load","GPU Core","GPU Total","GPU 3D","D3D 3D"));
  var gpuTemp=TempValue(Pick(gpu,"temperature","GPU Core","GPU Temperature","GPU Hot Spot"));
  var gpuMem=Value(Pick(gpu,"load","GPU Memory","D3D Dedicated Memory"));
  string uptime="Uptime --";
  if(collector){
   double seconds=N(root,"uptimeSeconds");
   if(seconds>=0&&seconds<TimeSpan.MaxValue.TotalSeconds){
    var t=TimeSpan.FromSeconds(seconds);uptime="Uptime "+(int)t.TotalDays+"d "+t.Hours+"h "+t.Minutes+"m";
   }
  }
  var diskLines=new List<string>();double total=0,free=0;
  if(collector&&root.ContainsKey("volumes")&&root["volumes"]!=null){
   foreach(var disk in Rows(root["volumes"])){
    double size=N(disk,"sizeBytes"),avail=N(disk,"freeBytes");
    if(size<=0||avail<0||avail>size||double.IsNaN(size+avail))continue;
    total+=size;free+=avail;
    diskLines.Add(Opt(disk,"name")+"   "+F(avail/1073741824)+" GiB free / "+F(size/1073741824)+" GiB   ("+MetricPercent(100*(size-avail)/size)+" used)");
   }
  }
  if(diskLines.Count==0)foreach(var disk in rows.Where(IsDisk).GroupBy(DeviceId)){
   var used=Pick(disk,"load","Used Space","Storage Used");
   if(used!=null)diskLines.Add(disk.Key+"   "+Value(used)+" used");
  }
  string storage=total>0?"Storage "+F(free/1073741824)+" GiB free":diskLines.Count>0?"Storage "+diskLines.Count+" drives reported":"Storage --";
  string gpuLine=JoinStats(new[]{LabelValue("GPU",gpuLoad),gpuTemp,LabelValue("VRAM",gpuMem)});
  var result=new Result("ONLINE","CPU "+MetricPercent(cpu)+"   /   RAM "+MetricPercent(ram)+"   /   "+hw.Temp,JoinStats(new[]{uptime,storage})){Ok=true,A=cpu,B=ram};
  result.Next=gpuLine!=""?gpuLine:hw.Banner!=""?hw.Banner:"Hardware sensors not reported";
  var lines=new List<string>{collector?"Windows OS metrics + LibreHardwareMonitor (if running)":"LibreHardwareMonitor only. Use the optional read-only Windows collector for boot uptime and disk capacity.",result.Main,result.Detail,result.Next};
  lines.AddRange(diskLines);
  if(hw.Details!=""){lines.Add("");lines.Add("HARDWARE SENSORS");lines.Add(hw.Details);}
  result.Lines=lines.ToArray();
  return result;
 }
 static async Task<Result> Secondary(HttpClient h,Station s){
  bool collector=!String.IsNullOrWhiteSpace(s.Key);
  if(collector)h.DefaultRequestHeaders.Add("X-Api-Key",s.Key.Trim());
  return SecondaryStats(await Read(h,collector?"metrics":"data.json"),collector);
 }
 internal static void SecondaryTests(){
  string hw="{\"Children\":[{\"SensorId\":\"/intelcpu/0/load/0\",\"Text\":\"CPU Total\",\"Value\":\"25 %\"},{\"SensorId\":\"/ram/load/0\",\"Text\":\"Memory\",\"Value\":\"45 %\"},{\"SensorId\":\"/intelcpu/0/temperature/1\",\"Text\":\"CPU Package\",\"Value\":\"50 \u00b0C\"},{\"SensorId\":\"/nvidiagpu/0/load/0\",\"Text\":\"GPU Core\",\"Value\":\"12 %\"}]}";
  var a=SecondaryStats(hw,false);
  if(!a.Ok||a.A!=25||a.B!=45||!a.Main.Contains("122")||!a.Next.Contains("12 %")||!a.Detail.Contains("Uptime --"))throw new Exception("Secondary sensor mode");
  var b=SecondaryStats("{\"schema\":\"homelabcommunity-secondary-v1\",\"cpuPercent\":30,\"ramPercent\":10,\"uptimeSeconds\":90061,\"volumes\":[{\"name\":\"C:\",\"sizeBytes\":107374182400,\"freeBytes\":53687091200}],\"hardware\":"+hw+"}",true);
  if(!b.Ok||b.A!=30||b.B!=10||!b.Detail.Contains("1d 1h 1m")||!b.Detail.Contains("50 GiB free"))throw new Exception("Secondary Windows metrics");
 }
}
