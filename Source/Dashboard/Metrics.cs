using System;
using System.Linq;
using System.Net.Http;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Globalization;
using D=System.Collections.Generic.Dictionary<string,object>;

class Playback {
 public double Fraction=double.NaN;
 public long Offset,Duration;
 public string Quality="",Rate="",Hardware="",Codec="",Location="NET --";
 public string Compact(bool narrow){
  return String.Join("  /  ",new[]{Quality+(narrow||Codec==""?"":" "+Codec),Rate,Hardware}.Where(x=>x!=""));
 }
 public string Percent {get{return double.IsNaN(Fraction)?"--":(Fraction*100).ToString("0")+"%";}}
 static string Clock(long ms){var t=TimeSpan.FromMilliseconds(ms);return t.TotalHours>=1?((int)t.TotalHours)+":"+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00"):t.Minutes+":"+t.Seconds.ToString("00");}
 public string Detail {get{return Location+"   /   "+Compact(false).Replace("HW D+E","HW decode + encode").Replace("BW ","Est. BW ")+"   |   "+(double.IsNaN(Fraction)?"Progress unavailable":Clock(Offset)+" / "+Clock(Duration)+" ("+Percent+")");}}
}
class Cache { public DateTime RecentExpires; public Poster[] Recent=new Poster[0]; public string RecentNote=""; public Dictionary<string,PosterEntry> Posters=new Dictionary<string,PosterEntry>();
 public DateTime Expires,Last;
 public double Rx,Tx;
 public string[] Upcoming=new string[0]; public Poster[] UpcomingArt=new Poster[0]; public string UpcomingNote="";
 public string[] Radios=new string[0];
 public string WanNote="";
}
partial class Probe {
 static double N(D d,string k){double n;return double.TryParse(Opt(d,k),NumberStyles.Float,CultureInfo.InvariantCulture,out n)?n:double.NaN;}
 static D[] Rows(object v){return ((System.Collections.IEnumerable)v).Cast<D>().ToArray();}
 static string F(double n){return double.IsNaN(n)?"—":n.ToString("0.##");}
 static string Get(D d,params string[] keys){foreach(string k in keys)if(d.ContainsKey(k)&&d[k]!=null)return d[k].ToString();return "—";}
 internal static Result DnsStats(string raw){
  var r=Interpret(0,raw);r.Ok=true;var d=Parse(raw);var q=(D)d["queries"];
  r.A=N(q,"percent_blocked");r.B=N(q,"total");
  r.Main=r.B.ToString("N0")+" DNS queries";
  r.Lines=new[]{r.Detail,"Forwarded   "+Opt(q,"forwarded")+"     Cached   "+Opt(q,"cached"),"Domains on lists   "+Opt(d,"gravity_size")};
  return r;
 }
 internal static void Traffic(Cache c,Result r,string raw,DateTime now){
  var rows=Rows(Parse(raw)["data"]);
  var w=rows.FirstOrDefault(x=>new[]{"id","name","descr","interface"}.Any(k=>new[]{"WAN"}.Contains(Opt(x,k).ToUpperInvariant())));
  if(w==null){r.Next="No WAN interface found";return;}
  double rx=N(w,"inbytes"),tx=N(w,"outbytes"),dt=(now-c.Last).TotalSeconds;
  if(double.IsNaN(rx+tx)){r.Next="Interface counters unavailable";return;}
  if(c.Last!=default(DateTime)&&dt>0&&dt<3720&&rx>=c.Rx&&tx>=c.Tx){
   r.A=(rx-c.Rx)*8/1000000/dt;r.B=(tx-c.Tx)*8/1000000/dt;
   r.Next="Down "+F(r.A)+"    Up "+F(r.B)+" Mb/s";
  }else r.Next="Collecting WAN baseline";
  c.Last=now;c.Rx=rx;c.Tx=tx;
  r.Lines=r.Lines.Concat(new[]{Opt(w,"descr")+"   "+Opt(w,"status")+"   "+Opt(w,"media"),"Received "+F(rx/1e9)+" GB    Sent "+F(tx/1e9)+" GB"}).ToArray();
 }
 static async Task<Result> Router(HttpClient h,Station s,string raw){
  var r=Interpret(1,raw);r.Ok=true;var d=(D)Parse(raw)["data"];
  r.Main+="   /   "+Fahrenheit(Get(d,"temp_c","temperature"));
  r.Detail="Uptime  "+Opt(d,"uptime");
  r.Lines=new[]{r.Main,r.Detail,"CPU   "+Opt(d,"cpu_model"),"Swap   "+Pct(d,"swap_usage")+"    MBUF   "+Pct(d,"mbuf_usage")};
  var c=s.Extra;
  if(DateTime.UtcNow<c.Expires){r.Next=c.WanNote;return r;}
  try{
   var wan=await Read(h,"api/v2/status/interfaces");
   Traffic(c,r,wan,DateTime.UtcNow);
  }catch(Exception e){
   string err=e is ApplicationException?e.Message:"unavailable";
   c.WanNote=r.Next="WAN "+err+"  •  View details";
   c.Expires=DateTime.UtcNow.AddSeconds(60);
  }
  return r;
 }
 internal static string Fahrenheit(string text){
  double n;string v=text.Trim().Replace(',','.').TrimEnd('C','F','°',' ','c','f');
  if(!double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out n)||double.IsNaN(n)||double.IsInfinity(n))return "Temp —";
  if(!text.Trim().EndsWith("F",StringComparison.OrdinalIgnoreCase))n=n*1.8+32;
  return n.ToString("0.#")+" °F";
 }
 internal static Uri SensorUri(Uri plex,string value){
  Uri u;
  if(!Uri.TryCreate(value,UriKind.Absolute,out u)||(u.Scheme!="http"&&u.Scheme!="https")||u.Host!=plex.Host||u.UserInfo!=""||u.Query!=""||u.Fragment!=""||(u.AbsolutePath!="/"&&u.AbsolutePath!="/data.json"))return null;
  return new Uri(u,"/data.json");
 }
 static IEnumerable<D> Sensors(D node){
  yield return node;
  if(node.ContainsKey("Children")&&node["Children"]!=null)
   foreach(var child in Rows(node["Children"]))foreach(var sensor in Sensors(child))yield return sensor;
 }
 internal static string CpuTemp(string body){
  var rows=Sensors(Parse(body)).Where(d=>Get(d,"SensorId").ToLowerInvariant().Contains("cpu/")&&Get(d,"SensorId").Contains("/temperature/")).ToArray();
  foreach(string label in new[]{"CPU Package","Core (Tctl/Tdie)","CPU (Tctl/Tdie)","Core (Tdie)","Core (Tctl)","Core Average","Core Max"}){
   foreach(var node in rows.Where(d=>Get(d,"Text")==label)){
    string value=Get(node,"Value");
    if(!value.Contains("°"))continue;
    string temp=Fahrenheit(value);if(temp!="Temp —")return temp;
   }
  }
  return "Temp —";
 }
 static async Task<string> GetSensor(Uri uri){
  if(uri==null)return "Temp —";
  try{
   using(var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false})){
    http.Timeout=TimeSpan.FromSeconds(2);http.MaxResponseContentBufferSize=2000000;
    return CpuTemp(await http.GetStringAsync(uri));
   }
  }catch{return "Temp —";}
 }
 static string Usage(XElement e,string key){
  double n;
  return e!=null&&double.TryParse((string)e.Attribute(key),NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&n>=0&&n<=100?n.ToString("0.#")+"%":"—";
 }
 internal static void HostSummary(Result r,string xml,string temp,string note){
  XElement e=null;
  try{e=XElement.Parse(xml).Descendants("StatisticsResources").OrderByDescending(x=>(long?)x.Attribute("at")??0).FirstOrDefault();}catch{}
  r.Host="CPU "+Usage(e,"hostCpuUtilization")+"   /   RAM "+Usage(e,"hostMemoryUtilization")+"   /   "+temp;
  r.HostInfo=r.Host+"\r\n"+(e==null?"Plex resource statistics unavailable "+note:"Plex process    CPU "+Usage(e,"processCpuUtilization")+"    RAM "+Usage(e,"processMemoryUtilization"));
  if(temp=="Temp —")r.HostInfo+="\r\n"+(note.Contains("sensor")?"CPU sensor unavailable. Check LibreHardwareMonitor and its CPU sensors.":"Set an optional LibreHardwareMonitor URL under Connection for CPU temperature.");
  if(r.Lines.Length==0)r.Next=r.Host;
 }
 static async Task<Result> PlexHost(HttpClient h,Station station,string raw){
  Result r=Streams(raw);string xml="",note=""; var artwork=FillPosters(h,station.Extra,r.Media);
  var sensor=GetHardware(SensorUri(h.BaseAddress,station.Site));
  try{
   using(var cancel=new System.Threading.CancellationTokenSource(2000))
   using(var response=await h.GetAsync("statistics/resources?timespan=6",cancel.Token)){
    if(response.IsSuccessStatusCode)xml=await response.Content.ReadAsStringAsync();
    else note="HTTP "+(int)response.StatusCode;
   }
  }catch{note="Request failed";}
  var hardware=await sensor; HostSummary(r,xml,hardware.Temp,note); r.HardwareLine=hardware.Banner; if(hardware.Details!="")r.HostInfo+="\r\n\r\nHARDWARE SENSORS\r\n"+hardware.Details; await artwork;
  if(!String.IsNullOrEmpty(station.Site))r.HostInfo=r.HostInfo.Replace("Set an optional LibreHardwareMonitor URL under Connection for CPU temperature.","CPU sensor unavailable. Check LibreHardwareMonitor and its CPU sensors.");
  return r;
 }
 static string Attr(XElement e,string key){return e==null?"":(string)e.Attribute(key)??"";}
 static long Milliseconds(XElement e,string key){
  long x;return long.TryParse(Attr(e,key),NumberStyles.Integer,CultureInfo.InvariantCulture,out x)&&x>=0&&x<=315360000000L?x:-1;
 }
 static int Positive(XElement e,string key){
  int x;return int.TryParse(Attr(e,key),NumberStyles.Integer,CultureInfo.InvariantCulture,out x)&&x>0&&x<int.MaxValue?x:0;
 }
 static XElement Active(XElement parent,string name){
  if(parent==null)return null;
  return parent.Elements(name).FirstOrDefault(e=>Attr(e,"selected")=="1"||Attr(e,"selected")=="true")??parent.Element(name);
 }
 static string Resolution(XElement media){
  string res=Attr(media,"videoResolution").Trim().ToLowerInvariant();
  int w=Positive(media,"width"),h=Positive(media,"height");
  if(res=="8k"||res=="4320"||res=="4320p"||w>=7600||h>=4200)return "8K";
  if(res=="4k"||res=="2160"||res=="2160p"||w>=3800||h>=2100)return "4K";
  if(res=="1440"||res=="1440p"||w>=2500||h>=1400)return "1440p";
  if(res=="1080"||res=="1080p"||w>=1900||h>=1080)return "1080p";
  if(res=="720"||res=="720p"||w>=1250||h>=720)return "720p";
  if(res=="sd"||res=="480"||res=="480p"||h>=400)return "SD";
  if(h>0)return h+"p";
  return "";
 }
 static bool HwOn(string value){
  value=value.Trim().ToLowerInvariant();
  return new[]{"1","true","qsv","vaapi","nvdec","nvenc","cuda","d3d11va","dxva2","videosecondary","amf","v4l2m2m","vulkan","mediacodec","mf","d3d12va"}.Contains(value);
 }
 static bool HwOff(string value){return value=="0"||value.Equals("false",StringComparison.OrdinalIgnoreCase)||value.Equals("none",StringComparison.OrdinalIgnoreCase)||value.Equals("software",StringComparison.OrdinalIgnoreCase);}
 internal static Playback PlaybackInfo(XElement m,XElement t){
  var p=new Playback{Location=NetworkLocation(m)};
  var media=Active(m,"Media");
  var part=Active(media,"Part");
  var video=part==null?null:part.Elements("Stream").Where(x=>Attr(x,"streamType")=="1").OrderByDescending(x=>Attr(x,"selected")=="1").FirstOrDefault();
  long duration=Milliseconds(m,"duration");if(duration<=0)duration=Milliseconds(media,"duration");
  long offset=Milliseconds(m,"viewOffset");
  if(duration>0&&offset>=0){p.Duration=duration;p.Offset=Math.Min(offset,duration);p.Fraction=(double)p.Offset/duration;}
  bool videoTrans=Attr(t,"videoDecision").Equals("transcode",StringComparison.OrdinalIgnoreCase);
  bool audioOnly=Attr(m,"type")=="track";
  string source=Resolution(media);
  string output=videoTrans?Resolution(t):source;
  p.Quality=audioOnly?"Audio":output!=""?output:videoTrans&&source!=""?"Src "+source:"Res --";
  p.Codec=(videoTrans?Attr(t,"videoCodec"):Attr(media,"videoCodec")).ToUpperInvariant();
  if(!videoTrans&&!audioOnly){
   string range=Attr(media,"videoDynamicRange")+" "+Attr(video,"colorTrc")+" "+Attr(video,"videoDynamicRange");
   if(Attr(video,"DOVIPresent")=="1"||range.IndexOf("dolby vision",StringComparison.OrdinalIgnoreCase)>=0)p.Quality+=" DV";
   else if(range.IndexOf("HDR",StringComparison.OrdinalIgnoreCase)>=0||range.IndexOf("smpte2084",StringComparison.OrdinalIgnoreCase)>=0||range.IndexOf("arib-std-b67",StringComparison.OrdinalIgnoreCase)>=0)p.Quality+=" HDR";
  }
  int rate=t==null?Positive(media,"bitrate"):Positive(t,"bitrate");
  if(rate>0)p.Rate=(rate/1000.0).ToString("0.##",CultureInfo.InvariantCulture)+" Mb/s";
  else {
   int bw=Positive(m.Element("Session"),"bandwidth");
   p.Rate=bw>0?"BW "+(bw/1000.0).ToString("0.##",CultureInfo.InvariantCulture)+" Mb/s":"Bitrate --";
  }
  if(videoTrans){
   string dec=Attr(t,"transcodeHwDecoding"),enc=Attr(t,"transcodeHwEncoding");
   bool d=HwOn(dec),e=HwOn(enc),full=HwOn(Attr(t,"transcodeHwFullPipeline"));
   p.Hardware=full||d&&e?"HW D+E":d?"HW decode":e?"HW encode":(HwOff(dec)&&HwOff(enc)||dec==""&&enc==""&&HwOff(Attr(t,"transcodeHwRequested")))?"SW video":"HW unknown";
  }
  return p;
 }
 internal static void PlaybackTests(){
  var direct=XElement.Parse("<Video type='movie' duration='7200000' viewOffset='1800000'><Media selected='0' videoResolution='720' bitrate='1000'/><Media selected='1' videoResolution='4k' videoCodec='hevc' bitrate='19500'><Part><Stream streamType='1' colorTrc='smpte2084'/></Part></Media></Video>");
  var a=PlaybackInfo(direct,null);
  if(a.Percent!="25%"||a.Quality!="4K HDR"||a.Rate!="19.5 Mb/s"||a.Hardware!="")throw new Exception("Plex direct quality/progress");
  var movie=XElement.Parse("<Video type='movie' duration='1000' viewOffset='1300'><Media videoResolution='4k' bitrate='10000'/><Session bandwidth='9000'/><TranscodeSession videoDecision='transcode' width='1920' height='800' bitrate='4200' videoCodec='h264' transcodeHwDecoding='vaapi' transcodeHwEncoding='vaapi' progress='12'/></Video>");
  var b=PlaybackInfo(movie,movie.Element("TranscodeSession"));
  if(b.Percent!="100%"||b.Quality!="1080p"||b.Rate!="4.2 Mb/s"||b.Hardware!="HW D+E")throw new Exception("Plex transcode playback");
  var fallback=XElement.Parse("<Video><Media videoResolution='1080'/><Session bandwidth='8000'/><TranscodeSession videoDecision='transcode' transcodeHwRequested='1' progress='99'/></Video>");
  var c=PlaybackInfo(fallback,fallback.Element("TranscodeSession"));
  if(c.Percent!="--"||c.Quality!="Src 1080p"||c.Rate!="BW 8 Mb/s"||c.Hardware!="HW unknown")throw new Exception("Plex missing fields");
  var sw=XElement.Parse("<Video><TranscodeSession videoDecision='transcode' transcodeHwDecoding='0' transcodeHwEncoding='0'/></Video>");
  if(PlaybackInfo(sw,sw.Element("TranscodeSession")).Hardware!="SW video")throw new Exception("Plex software transcode");
 }
 internal static Result Streams(string raw){
  var r=Interpret(2,raw);r.Ok=true;var list=new List<string>();var posters=new List<Poster>();var playback=new List<Playback>();int trans=0,count=0;
  foreach(var m in XElement.Parse(raw).Elements().Where(x=>x.Attribute("type")!=null)){
   var p=m.Element("Player")??new XElement("Player");
   var user=m.Element("User")??new XElement("User");
   var t=m.Element("TranscodeSession");
   string mode=t==null?"Direct":(string)t.Attribute("videoDecision")=="transcode"?"Video transcode":(string)t.Attribute("audioDecision")=="transcode"?"Audio transcode":"Remux / transcode";
   playback.Add(PlaybackInfo(m,t)); if(t!=null)trans++;
   count++;
   string title=(string)m.Attribute("title")??"Unknown title";
   string series=(string)m.Attribute("grandparentTitle");
   if(!String.IsNullOrWhiteSpace(series)){
    int season,episode;
    string code=(string)m.Attribute("type")=="episode"&&int.TryParse((string)m.Attribute("parentIndex"),out season)&&int.TryParse((string)m.Attribute("index"),out episode)?" S"+season.ToString("00")+"E"+episode.ToString("00"):"";
    title=series+code+"  /  "+title;
   }else if(m.Attribute("year")!=null)title+=" ("+m.Attribute("year").Value+")";
   posters.Add(new Poster{Title=title,Note=(string)user.Attribute("title")??"Viewer",Path=PlexPoster(m)}); list.Add(((string)user.Attribute("title")??"Viewer")+"   |   "+title);
   list.Add(((string)p.Attribute("state")??"Unknown")+"   /   "+((string)p.Attribute("title")??(string)p.Attribute("product")??"Unknown device")+"   /   "+mode+"   "+tSafe(t,"speed"));
  }
  r.A=count;r.B=trans;r.Media=posters.ToArray();r.Playback=playback.ToArray();r.Lines=list.ToArray();r.Next=count==0?"No active streams":"";return r;
 }
 static string tSafe(XElement t,string k){
  double speed;
  return t!=null&&double.TryParse((string)t.Attribute(k),NumberStyles.Float,CultureInfo.InvariantCulture,out speed)&&speed>0?speed.ToString("0.##")+"×":"";
 }
 internal static Result Downloads(string raw){
  var r=Interpret(4,raw);r.Ok=true;var q=(D)Parse(raw)["queue"];
  double total=N(q,"mb"),left=N(q,"mbleft");
  r.A=N(q,"kbpersec")/1024;
  r.B=total>0?Math.Max(0,Math.Min(100,100*(1-left/total))):double.NaN;
  string eta=Opt(q,"timeleft");TimeSpan wait;
  if(TimeSpan.TryParse(eta,out wait)&&wait.TotalSeconds>0&&wait.TotalDays<365&&r.A>0)eta+="   •   "+DateTime.Now.Add(wait).ToString("ddd HH:mm");
  r.Next=total>0?F(r.B)+"% complete   /   "+(r.A>0?"ETA "+eta:"Waiting"):"Queue empty";
  var lines=new List<string>{r.Next,r.Detail};
  if(q.ContainsKey("slots"))foreach(var slot in Rows(q["slots"]))lines.Add(Opt(slot,"percentage")+"%   "+Opt(slot,"filename")+"   "+Opt(slot,"timeleft"));
  r.Lines=lines.ToArray();return r;
 }
 internal static string[] Releases(int i,string raw,DateTime today){
  var rows=Json().Deserialize<D[]>(raw);var list=new List<Tuple<DateTime,string>>();
  foreach(var item in rows){
   var series=item.ContainsKey("series")?item["series"] as D:null;
   string title=Opt(item,"title");
   if(i==5&&series!=null)title=Opt(series,"title")+"  S"+Opt(item,"seasonNumber")+"E"+Opt(item,"episodeNumber")+"  "+title;
   foreach(string key in i==5?new[]{"airDateUtc"}:new[]{"inCinemas","digitalRelease","physicalRelease"}){
    DateTime date;
    if(!DateTime.TryParse(Opt(item,key),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out date))continue;
    if(i==5)date=date.ToLocalTime();
    if(date.Date<today||date.Date>=today.AddDays(14))continue;
    var kind=i==5?date.ToString("HH:mm"):key=="inCinemas"?"Theater":key=="digitalRelease"?"Digital":"Disc";
    list.Add(Tuple.Create(date,date.ToString("MMM dd")+"   "+kind+"   "+title));
   }
  }
  return list.OrderBy(x=>x.Item1).Select(x=>x.Item2).DefaultIfEmpty("No releases listed in the next 14 days").ToArray();
 }
 static async Task Calendar(int i,HttpClient h,Station s,Result r){
  var c=s.Extra;var day=DateTime.Today;
  if(c.Expires<=DateTime.UtcNow){
   try{
    string uri="api/v3/calendar?start="+day.AddDays(-1).ToString("yyyy-MM-dd")+"&end="+day.AddDays(15).ToString("yyyy-MM-dd")+(i==5?"&includeSeries=true":"");
    string raw=await Read(h,uri); c.Upcoming=Releases(i,raw,day); c.UpcomingArt=UpcomingPosters(i,raw,day); c.UpcomingNote="";
    c.Expires=DateTime.UtcNow.AddMinutes(15);
   }catch{c.UpcomingArt=new Poster[0];c.UpcomingNote="Calendar unavailable";c.Upcoming=new[]{"Calendar unavailable • retrying in 60s"};c.Expires=DateTime.UtcNow.AddMinutes(1);}
  }
  r.Next=c.Upcoming.FirstOrDefault();r.Lines=c.Upcoming; r.UpcomingMedia=c.UpcomingArt.Where(p=>p.Date.Date>=day&&p.Date.Date<day.AddDays(14)).Select(p=>new Poster{Title=p.Title,Note=p.Note,Path=p.Path,Date=p.Date}).ToArray(); r.UpcomingNote=c.UpcomingNote;
 }

 static async Task<Result> Network(HttpClient h,string p,Station s){
  var devices=await Read(h,p+"devices?limit=100");var clients=await Read(h,p+"clients?limit=100");
  var r=Wifi(devices,clients);r.Ok=true;r.A=N(Parse(clients),"totalCount");
  var ds=Rows(Parse(devices)["data"]);var cs=Rows(Parse(clients)["data"]);
  r.B=cs.Count(x=>Opt(x,"type")=="WIRELESS");
  r.Next=r.B+" wireless   /   "+cs.Length+" clients shown";
  var c=s.Extra;
  if(c.Expires<DateTime.UtcNow){
   c.Radios=await Task.WhenAll(ds.Take(8).Select(async d=>{
    try{
     if(Opt(d,"state")!="ONLINE")return "";
     var j=Parse(await Read(h,p+"devices/"+Uri.EscapeDataString(V(d,"id"))+"/statistics/latest"));
     return "   CPU "+Pct(j,"cpuUtilizationPct")+"   RAM "+Pct(j,"memoryUtilizationPct");
    }catch{return "";}
   }));
   c.WanNote=String.Join("|",ds.Select(d=>Opt(d,"id")));
   c.Expires=DateTime.UtcNow.AddMinutes(1);
  }
  var ids=c.WanNote.Split('|');
  var lines=new List<string>{"DEVICES   /   first 100   •   CPU and RAM for first 8 where available"};
  foreach(var d in ds){
   string id=Opt(d,"id");int k=Array.IndexOf(ids,id);
   lines.Add(Get(d,"name","model")+"   "+Opt(d,"model")+"   "+Opt(d,"state")+"   "+cs.Count(x=>id!="-"&&Opt(x,"uplinkDeviceId")==id)+" clients"+(k>=0&&k<c.Radios.Length?c.Radios[k]:""));
  }
  lines.Add("\r\nCLIENTS   /   first 100");
  lines.AddRange(cs.Select(x=>Get(x,"name","macAddress")+"   "+Opt(x,"type")+"   "+Opt(x,"ipAddress")));
  r.Lines=lines.ToArray();return r;
 }
}
