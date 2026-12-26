using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using D=System.Collections.Generic.Dictionary<string,object>;

class Poster {
 public string Title="",Note="",Path="";
 public DateTime Date;
 public int Imports;
 public byte[] Image;
}
class PosterEntry { public byte[] Image; public DateTime Expires; }
partial class Probe {
 internal static string PlexPoster(XElement m){
  string path=(string)m.Attribute("grandparentThumb");
  if(!SafePlexPoster(path))path=(string)m.Attribute("thumb");
  return SafePlexPoster(path)?path:"";
 }
 static bool SafePlexPoster(string path){
  return path!=null&&Regex.IsMatch(path,@"^/library/metadata/[0-9]+/thumb(?:/[0-9]+)?$");
 }
 internal static Poster[] Imported(int i,string raw,DateTime now){
  var list=new Dictionary<int,Poster>();
  foreach(var d in Json().Deserialize<D[]>(raw)){
   string evt=Opt(d,"eventType");
   if(!evt.Equals("downloadFolderImported",StringComparison.OrdinalIgnoreCase)&&evt!="3")continue;
   DateTimeOffset date;
   if(!DateTimeOffset.TryParse(Opt(d,"date"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out date)||date.UtcDateTime<now.AddHours(-72)||date.UtcDateTime>now.AddMinutes(5))continue;
   string key=i==5?"series":"movie"; int id;
   if(!int.TryParse(Opt(d,key+"Id"),out id)||id<=0)continue;
   D media=d.ContainsKey(key)?d[key] as D:null;
   string title=media==null?Opt(d,"sourceTitle"):Opt(media,"title");
   if(String.IsNullOrWhiteSpace(title)||title=="-")title="Title "+id;
   if(i==6&&media!=null&&N(media,"year")>0)title+=" ("+Opt(media,"year")+")";
   string ep="";
   var episode=d.ContainsKey("episode")?d["episode"] as D:null;
   if(i==5&&episode!=null)ep="S"+Opt(episode,"seasonNumber").PadLeft(2,'0')+"E"+Opt(episode,"episodeNumber").PadLeft(2,'0')+"  "+Opt(episode,"title");
   Poster p;
   if(!list.TryGetValue(id,out p)){
    p=new Poster{Path="MediaCover/"+id+"/poster-250.jpg"};list.Add(id,p);
   }
   p.Imports++;
   if(date.UtcDateTime>=p.Date){p.Date=date.UtcDateTime;p.Title=title;p.Note=ep;}
  }
  return list.Values.OrderByDescending(p=>p.Date).ToArray();
 }
 static string[] CoverPaths(string path,bool sonarr){
  if(SafePlexPoster(path))return new[]{path};
  if(String.IsNullOrEmpty(path)||!Regex.IsMatch(path,@"^MediaCover/[0-9]+/poster-250\.jpg$"))return new string[0];
  string api="api/v3/"+path.ToLowerInvariant(), full=path.Replace("poster-250.jpg","poster.jpg"),apiFull=api.Replace("poster-250.jpg","poster.jpg");
  return sonarr?new[]{api,apiFull,path,full}:new[]{path,api,full,apiFull};
 }
 static async Task<byte[]> FetchPoster(HttpClient h,string path,bool sonarr){
  using(var timeout=new CancellationTokenSource(3500)){
   foreach(string candidate in CoverPaths(path,sonarr)){
    if(timeout.IsCancellationRequested)break;
    var result=await FetchPosterFile(h,candidate,timeout.Token);
    if(result!=null)return result;
   }
  }
  return null;
 }
 static async Task<byte[]> FetchPosterFile(HttpClient h,string path,CancellationToken token){
  if(String.IsNullOrEmpty(path))return null;
  // Candidate paths are fixed local endpoints. No remote artwork URLs or redirects.


  try{
   {
    Uri uri=new Uri(h.BaseAddress,path);
    using(var response=await h.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token)){
     if(!response.IsSuccessStatusCode)return null;
     var len=response.Content.Headers.ContentLength;
     if(len.HasValue&&len.Value>3000000)return null;
     using(var stream=await response.Content.ReadAsStreamAsync())using(var bytes=new MemoryStream()){
      var buffer=new byte[8192];int read;
      while((read=await stream.ReadAsync(buffer,0,buffer.Length,token))>0){
       if(bytes.Length+read>3000000)return null;
       bytes.Write(buffer,0,read);
      }
      bytes.Position=0;
      using(var image=System.Drawing.Image.FromStream(bytes,false,true)){
       if(image.Width>10000||image.Height>10000)return null;
       double scale=Math.Min(1,Math.Min(240.0/image.Width,360.0/image.Height));
       using(var thumbnail=new Bitmap(Math.Max(1,(int)(image.Width*scale)),Math.Max(1,(int)(image.Height*scale))))
       using(var g=Graphics.FromImage(thumbnail))using(var output=new MemoryStream()){
        g.Clear(Color.FromArgb(21,28,39));g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(image,0,0,thumbnail.Width,thumbnail.Height);
        thumbnail.Save(output,ImageFormat.Jpeg);return output.ToArray();
       }
      }
     }
    }
   }
  }catch{return null;}
 }
 static async Task FillPosters(HttpClient h,Cache cache,Poster[] items,bool sonarr=false){
  var now=DateTime.UtcNow;
  var paths=items.Select(p=>p.Path).Where(p=>!String.IsNullOrEmpty(p)).Distinct().ToArray();
  foreach(var key in cache.Posters.Where(x=>x.Value.Expires<=now).Select(x=>x.Key).ToArray())cache.Posters.Remove(key);
  var missing=paths.Where(p=>!cache.Posters.ContainsKey(p)).Take(8).ToArray();
  var images=await Task.WhenAll(missing.Select(p=>FetchPoster(h,p,sonarr)));
  for(int j=0;j<missing.Length;j++)cache.Posters[missing[j]]=new PosterEntry{Image=images[j],Expires=now.AddMinutes(images[j]==null?2:60)};
  foreach(var p in items){PosterEntry entry;p.Image=cache.Posters.TryGetValue(p.Path,out entry)?entry.Image:null;}
  foreach(var key in cache.Posters.Keys.Where(k=>!paths.Contains(k)).Take(Math.Max(0,cache.Posters.Count-250)).ToArray())cache.Posters.Remove(key);
 }
 static async Task RecentMedia(int i,HttpClient h,Station s,Result r){
  var c=s.Extra;var now=DateTime.UtcNow;
  if(now>=c.RecentExpires){
   try{
    var since=Uri.EscapeDataString(now.AddHours(-72).ToString("o",CultureInfo.InvariantCulture));
    string path="api/v3/history/since?date="+since+(i==5?"&includeSeries=true&includeEpisode=true":"&includeMovie=true");
    c.Recent=Imported(i,await Read(h,path),now);
    c.RecentNote="";c.RecentExpires=now.AddSeconds(60);
   }catch{c.RecentNote="History unavailable";c.RecentExpires=now.AddSeconds(60);}
  }
  // Copy the snapshot so background polling never changes the active paint data.
  r.Media=c.Recent.Where(p=>p.Date>=now.AddHours(-72)).Select(p=>new Poster{Title=p.Title,Note=p.Note,Path=p.Path,Date=p.Date,Imports=p.Imports}).ToArray();
  r.MediaNote=c.RecentNote;
  await FillPosters(h,c,r.Media.Concat(r.UpcomingMedia).ToArray(),i==5);
 }
 class ArtworkMock:HttpMessageHandler{
  internal List<string> Requests=new List<string>();
  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
   Requests.Add(request.RequestUri.AbsolutePath);
   var response=new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
   if(request.RequestUri.AbsolutePath=="/sonarr/api/v3/mediacover/7/poster.jpg"){
    response.StatusCode=System.Net.HttpStatusCode.OK;
    using(var b=new Bitmap(100,150))using(var m=new MemoryStream()){
     b.Save(m,ImageFormat.Jpeg);response.Content=new ByteArrayContent(m.ToArray());
    }
   }
   return Task.FromResult(response);
  }
 }
 internal static void PosterTests(){
  var mock=new ArtworkMock();
  using(var client=new HttpClient(mock)){
   client.BaseAddress=new Uri("http://example.invalid/sonarr/");
   var result=Task.Run(()=>FetchPoster(client,"MediaCover/7/poster-250.jpg",true)).GetAwaiter().GetResult();
   if(result==null||!mock.Requests.SequenceEqual(new[]{"/sonarr/api/v3/mediacover/7/poster-250.jpg","/sonarr/api/v3/mediacover/7/poster.jpg"}))throw new Exception("Sonarr API artwork fallback");
  }
  if(CoverPaths("https://example.invalid/evil",true).Length!=0||CoverPaths("MediaCover/7/poster-250.jpg",false)[0]!="MediaCover/7/poster-250.jpg")throw new Exception("Artwork safety / Radarr");
  var now=DateTime.UtcNow;
  string recent=now.AddHours(-4).ToString("o"),old=now.AddHours(-73).ToString("o");
  string row="{\"seriesId\":7,\"series\":{\"title\":\"Sample\"},\"episode\":{\"seasonNumber\":1,\"episodeNumber\":2},\"eventType\":\"downloadFolderImported\",\"date\":\""+recent+"\"}";
  var items=Imported(5,"["+row+","+row+","+row.Replace(recent,old)+","+row.Replace("downloadFolderImported","grabbed")+"]",now);
  if(items.Length!=1||items[0].Imports!=2||items[0].Path!="MediaCover/7/poster-250.jpg"||!items[0].Note.StartsWith("S01E02"))throw new Exception("72-hour import filter");
  var movie=Imported(6,"["+row.Replace("series","movie")+"]",now);
  if(movie.Length!=1||movie[0].Title!="Sample")throw new Exception("Movie history");
  if(PlexPoster(XElement.Parse("<Video grandparentThumb='/library/metadata/42/thumb/123' thumb='/library/metadata/43/thumb/123'/>"))!="/library/metadata/42/thumb/123"||PlexPoster(XElement.Parse("<Video thumb='https://example.org/a.jpg'/>"))!="")throw new Exception("Poster URI");
 }
}
