using System;
using System.Linq;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using System.Globalization;
using System.Drawing;
using D=System.Collections.Generic.Dictionary<string,object>;

class WeatherReading {
 public string City,Condition,Time;
 public double Temp,Feels,Humidity,Wind,High,Low,Rain;
 public string Num(double n){return double.IsNaN(n)?"--":n.ToString("0",CultureInfo.InvariantCulture);}
 public string Degree(double n){return Num(n)+"\u00b0";}
 public string Forecast="";
 public int Code;
}
partial class Probe {
 internal class WeatherLocation { public string Name; public double Lat,Lon; }
 internal static WeatherLocation[] WeatherLocations(Station s){
  if(String.IsNullOrEmpty(s.Url))return new WeatherLocation[0];
  var a=Json().Deserialize<WeatherLocation[]>(s.Url);
  if(a==null||a.Length<1||a.Length>4||a.Any(v=>v==null||String.IsNullOrWhiteSpace(v.Name)||v.Name.Length>32||Double.IsNaN(v.Lat)||Double.IsNaN(v.Lon)||Math.Abs(v.Lat)>90||Math.Abs(v.Lon)>180))throw new FormatException("Invalid weather locations");
  return a;
 }
 const string WeatherFields="&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m&daily=temperature_2m_max,temperature_2m_min,precipitation_probability_max,weather_code&temperature_unit=fahrenheit&wind_speed_unit=mph&timezone=auto&forecast_days=3";
 static string WeatherCondition(int c){
  if(c==0)return "Clear";if(c==1)return "Mainly clear";if(c==2)return "Partly cloudy";if(c==3)return "Overcast";
  if(c==45||c==48)return "Fog";if(c>=51&&c<=57)return "Drizzle";if(c>=61&&c<=67)return "Rain";if(c>=71&&c<=77)return "Snow";if(c>=80&&c<=82)return "Showers";if(c==85||c==86)return "Snow showers";if(c>=95&&c<=99)return "Thunderstorm";return "Unknown";
 }
 static double WeatherDaily(D d,string key,int index){
  if(!d.ContainsKey(key))return double.NaN;
  var a=d[key] as System.Collections.IList;
  double n;return a!=null&&index<a.Count&&a[index]!=null&&double.TryParse(Convert.ToString(a[index],CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out n)?n:double.NaN;
 }
 static string WeatherDate(D d,int index){
  var a=d.ContainsKey("time")?d["time"] as System.Collections.IList:null;DateTime day;
  return a!=null&&index<a.Count&&DateTime.TryParseExact(Convert.ToString(a[index]),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day)?day.ToString("ddd MMM d",CultureInfo.InvariantCulture):"Day "+(index+1);
 }
 internal static Result WeatherParse(string raw,string[] cities){
  var locations=raw.TrimStart().StartsWith("[")?Json().Deserialize<D[]>(raw):new[]{Json().Deserialize<D>(raw)};
  if(locations==null||locations.Length!=cities.Length)throw new FormatException("Unexpected weather location count");
  var readings=new List<WeatherReading>();var lines=new List<string>{"Weather data by Open-Meteo (open-meteo.com) / model estimates","Times are local to each location; precipitation probability is the daily maximum.",""};
  for(int i=0;i<cities.Length;i++){
   var loc=locations[i]; D current=loc["current"] as D,daily=loc["daily"] as D;
   if(current==null||daily==null)throw new FormatException("Missing weather data");
   double num=N(current,"weather_code");int code=double.IsNaN(num)?-1:(int)num;
   var r=new WeatherReading{City=cities[i],Code=code,Condition=WeatherCondition(code),Time=Opt(current,"time"),Temp=N(current,"temperature_2m"),Feels=N(current,"apparent_temperature"),Humidity=N(current,"relative_humidity_2m"),Wind=N(current,"wind_speed_10m"),High=WeatherDaily(daily,"temperature_2m_max",0),Low=WeatherDaily(daily,"temperature_2m_min",0),Rain=WeatherDaily(daily,"precipitation_probability_max",0)};
   if(double.IsNaN(r.Temp))throw new FormatException("Temperature unavailable");
   lines.Add(r.City.ToUpperInvariant()+"  /  "+r.Degree(r.Temp)+"F  "+r.Condition+"  /  "+r.Time.Replace("T"," "));
   lines.Add("Feels "+r.Degree(r.Feels)+"  /  Humidity "+r.Num(r.Humidity)+"%  /  Wind "+r.Num(r.Wind)+" mph");
   for(int day=0;day<3;day++){
    double wc=WeatherDaily(daily,"weather_code",day);
    lines.Add(WeatherDate(daily,day)+"    H "+r.Degree(WeatherDaily(daily,"temperature_2m_max",day))+"   L "+r.Degree(WeatherDaily(daily,"temperature_2m_min",day))+"   Precip "+r.Num(WeatherDaily(daily,"precipitation_probability_max",day))+"%   "+WeatherCondition(double.IsNaN(wc)?-1:(int)wc));
   }
   lines.Add("");readings.Add(r);
  }
  return new Result("ONLINE",cities.Length+" local forecasts","Weather data by Open-Meteo"){Ok=true,Weather=readings.ToArray(),A=readings[0].Temp,B=double.NaN,Lines=lines.ToArray()};
 }
 internal static async Task<Result> WeatherCheck(Station s){
  try{
   using(var handler=new HttpClientHandler{AllowAutoRedirect=false})
   using(var h=new HttpClient(handler)){
    h.Timeout=TimeSpan.FromSeconds(15);
    var a=WeatherLocations(s);if(a.Length==0)return new Result("SETUP","Add weather locations","Click to configure");var url="https://api.open-meteo.com/v1/forecast?latitude="+String.Join(",",a.Select(v=>v.Lat.ToString(CultureInfo.InvariantCulture)))+"&longitude="+String.Join(",",a.Select(v=>v.Lon.ToString(CultureInfo.InvariantCulture)))+WeatherFields;using(var response=await h.GetAsync(url)){
     if(!response.IsSuccessStatusCode)return new Result("REVIEW","Weather HTTP "+(int)response.StatusCode,"Open-Meteo unavailable");
     return WeatherParse(await response.Content.ReadAsStringAsync(),a.Select(v=>v.Name).ToArray());
    }
   }
  }catch(TaskCanceledException){return new Result("TIMEOUT","Weather timed out","Check internet connection");}
  catch(HttpRequestException){return new Result("ERROR","Weather connection failed","Check internet connection");}
  catch(Exception){return new Result("REVIEW","Weather data unavailable","Unexpected forecast response");}
 }
 internal static Result WeatherTests(){
  var one="{\"current\":{\"time\":\"2026-12-26T08:00\",\"temperature_2m\":52.2,\"apparent_temperature\":48,\"relative_humidity_2m\":85,\"wind_speed_10m\":6,\"weather_code\":2},\"daily\":{\"time\":[\"2026-12-26\",\"2026-12-27\",\"2026-12-28\"],\"temperature_2m_max\":[58,61,59],\"temperature_2m_min\":[40,42,44],\"precipitation_probability_max\":[20,30,0],\"weather_code\":[2,61,0]}}";
  var settings=new Station{Url=Json().Serialize(new[]{new WeatherLocation{Name="Sample",Lat=0,Lon=0}})};if(WeatherLocations(new Station()).Length!=0||WeatherLocations(settings)[0].Name!="Sample"||WeatherParse(one,new[]{"Sample"}).Weather.Length!=1)throw new Exception("Weather settings");var r=WeatherParse("["+String.Join(",",Enumerable.Repeat(one,4))+"]",new[]{"North","South","East","West"});
  if(r.Weather.Length!=4||r.Weather[3].City!="West"||r.A!=52.2||r.Weather[0].Rain!=20||!r.Lines.Any(s=>s.Contains("Sun Dec 27")))throw new Exception("Weather parser");
  return r;
 }
}
partial class Lab {
 void WeatherSetup(){
  using(var d=Dialog("Weather locations")){
   d.ClientSize=new Size(730,350);
   Place(d,new System.Windows.Forms.Label{Text="Enter 1–4 location names and decimal latitude/longitude. Blank rows are skipped. Coordinates are sent to Open-Meteo only after saving.",ForeColor=dim},18,14,694,55);
   var old=Probe.WeatherLocations(cfg[8]);var fields=new System.Windows.Forms.TextBox[4,3];
   string[] labels={"Display name","Latitude (-90 to 90)","Longitude (-180 to 180)"};
   for(int k=0;k<3;k++)Place(d,new System.Windows.Forms.Label{Text=labels[k],ForeColor=ink},18+k*230,72,220,24);
   for(int j=0;j<4;j++)for(int k=0;k<3;k++)fields[j,k]=Place(d,new System.Windows.Forms.TextBox{BackColor=panel,ForeColor=ink,MaxLength=32,Text=j>=old.Length?"":k==0?old[j].Name:(k==1?old[j].Lat:old[j].Lon).ToString(CultureInfo.InvariantCulture)},18+k*230,105+j*40,215,28);
   ActionButton(d,"Save",18,280,()=>{
    var list=new List<Probe.WeatherLocation>();
    for(int j=0;j<4;j++){var n=fields[j,0].Text.Trim();var la=fields[j,1].Text.Trim();var lo=fields[j,2].Text.Trim();if(n==""&&la==""&&lo=="")continue;double lat,lon;if(n==""||!Double.TryParse(la,NumberStyles.Float,CultureInfo.InvariantCulture,out lat)||!Double.TryParse(lo,NumberStyles.Float,CultureInfo.InvariantCulture,out lon)||Double.IsNaN(lat)||Double.IsNaN(lon)||Math.Abs(lat)>90||Math.Abs(lon)>180){System.Windows.Forms.MessageBox.Show("Enter a name and valid decimal coordinates for each location.");return;}list.Add(new Probe.WeatherLocation{Name=n,Lat=lat,Lon=lon});}
    var next=(Station[])cfg.Clone();next[8]=new Station{Url=list.Count==0?"":new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(list)};
    try{System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));System.IO.File.WriteAllBytes(path+".tmp",Pack(next));if(System.IO.File.Exists(path))System.IO.File.Replace(path+".tmp",path,path+".bak");else System.IO.File.Move(path+".tmp",path);cfg=next;ResetPanel(8);d.Close();RefreshAll();}catch{System.Windows.Forms.MessageBox.Show("Weather settings could not be saved.");}
   });
   ActionButton(d,"Cancel",573,280,()=>d.Close());d.ShowDialog(this);
  }
 }
 void WeatherPanel(Graphics g,Result r,int x,int y,int w,int h){
  Txt(g,"LOCAL WEATHER",x,y+2,w/2,22,17,tones[8]);
  Txt(g,r.State+"  "+Clock(8),x+w/2,y+2,w-w/2,22,15,r.Ok?mint:gold,true);
  if(r.Weather.Length==0){Txt(g,r.Main,x,y+29,w,26,20,ink);Txt(g,r.Detail,x,y+56,w,20,14,dim);return;}
  int cols=Math.Min(r.Weather.Length,w>=760?4:2),rows=(r.Weather.Length+cols-1)/cols,top=26;
  bool source=h>=116;int pitch=Math.Max(26,(h-top-(source?19:2))/rows),cell=w/cols;
  for(int j=0;j<r.Weather.Length;j++){
   var a=r.Weather[j];int xx=x+(j%cols)*cell,yy=y+top+(j/cols)*pitch;
   Fill(g,C("101722"),xx,yy,cell-4,pitch-3);
   int tw=Math.Min(72,cell/3);Color temp=a.Temp>=90?gold:a.Temp<=40?blue:ink;
   Txt(g,a.City,xx+5,yy+1,cell-tw-10,19,15,tones[8]);
   Txt(g,a.Degree(a.Temp)+"F",xx+cell-tw-7,yy+1,tw,21,20,temp,true);
   if(pitch>=38)Txt(g,a.Condition+"  H "+a.Degree(a.High)+"  L "+a.Degree(a.Low),xx+5,yy+21,cell-13,16,13,dim);
   if(pitch>=57)Txt(g,"Rain "+a.Num(a.Rain)+"%   Wind "+a.Num(a.Wind)+" mph",xx+5,yy+38,cell-13,16,13,dim);
   if(pitch>=76)Txt(g,"Feels "+a.Degree(a.Feels)+"   Humidity "+a.Num(a.Humidity)+"%",xx+5,yy+55,cell-13,16,13,dim);
  }
  if(source)Txt(g,"Open-Meteo   /   Click for 3-day forecasts",x,y+h-19,w,17,12,dim);
 }
}
