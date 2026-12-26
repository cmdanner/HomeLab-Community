using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Media;

class DarkCaptionForm:Form {
 protected static readonly Icon Emblem=new Icon(typeof(DarkCaptionForm),"Community.ico");
 public DarkCaptionForm(){Icon=Emblem;}
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
 static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
 protected override void OnHandleCreated(EventArgs e){
  base.OnHandleCreated(e);
  if(SystemInformation.HighContrast)return;
  int dark=1,caption=ColorTranslator.ToWin32(Color.FromArgb(8,10,15)),text=ColorTranslator.ToWin32(Color.FromArgb(145,154,174));
  try{
   DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
   DwmSetWindowAttribute(Handle,35,ref caption,sizeof(int));
   DwmSetWindowAttribute(Handle,36,ref text,sizeof(int));
  }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
 }
}
partial class Lab {
 class PointSample {public DateTime Time;public double A,B;}
 List<PointSample>[] plots=names.Select(n=>new List<PointSample>()).ToArray();
 string[] units={"Blocked %","Down / Up Mb/s","Sessions / Transcodes","Clients / Wireless","MiB/s","Queue","Queue","CPU % / RAM %","Temperature (F)","Battery % / Load %"};
 DateTime[] due=new DateTime[10],last=new DateTime[10];
 bool[] polling=new bool[10],alarm=new bool[10];
 int[] misses=new int[10],rates={2,5,10,15,30,60};
 int[] latency=new int[10]; int[] seconds={10,5,5,15,5,15,15,10,600,10,60,60};
 static int[] ReadSeconds(string[] v){
  if(v.Length<5){
   int old=int.Parse(v[0]);
   if(old<2||old>60)throw new FormatException();
   return new[]{10,2,2,15,2,15,15,10}.Select(min=>Math.Max(old,min)).Concat(new[]{600,10,60,60}).ToArray();
  }
  var values=v[4].Split(',').Select(int.Parse).ToArray();
  if(values.Length==7)values=values.Concat(new[]{10}).ToArray(); if(values.Length==8)values=values.Concat(new[]{600,10}).ToArray(); if(values.Length==9)values=values.Concat(new[]{10}).ToArray(); if(values.Length==10)values=values.Concat(new[]{60,60}).ToArray(); if(values.Length!=12||values.Any(n=>n<2||n>3600)||values[8]<300||values[10]<15||values[11]<15)throw new FormatException();
  return values;
 }
 static string[] Preferences(int[] times,bool audio,bool notify,List<int> ids){
  return new[]{"5",audio.ToString(),notify.ToString(),String.Join(",",ids),String.Join(",",times)};
 }
 void ApplyTimes(int[] values){
  for(int i=0;i<10;i++)if(seconds[i]!=values[i]){
   seconds[i]=values[i];
   if(!polling[i])due[i]=last[i].AddSeconds(Math.Max(values[i],misses[i]>0?10:2));
  }
  seconds[10]=values[10];seconds[11]=values[11];
 }
 bool sound=true,popup=true;
 List<int> order=new List<int>{2,7,5,6,4,1,3,0,8,9,10,11};
 List<string> events=new List<string>();
 NotifyIcon tray=new NotifyIcon{Icon=Emblem,Text="Home Lab Community"};
 string pref=Path.ChangeExtension(path,"dashboard");
 readonly VScrollBar viewers=new VScrollBar{Visible=false,SmallChange=1};
 static int ColumnsFor(int width,int n){
  if(n<3||width<660)return 1;
  if(width>=1320&&n>=5)return 3;
  return 2;
 }
 void PlexRows(Graphics g,Result r,int x,int y,int width,int h){
  int n=r.Lines.Length/2,cols=ColumnsFor(width,n);
  int headerBase=width<800&&!(width>=650&&h<140)?49:30,total=(n+cols-1)/cols; bool showHardware=(r.HardwareLine!="")&&(h>=160||n==0); int head=headerBase+(showHardware?20:0); string inlineStorage="";
  int reserve=h>=180?46:24; int pitch=Math.Min(64,Math.Max(54,(h-head-reserve)/Math.Max(1,Math.Min(3,total)))); int visible=Math.Min(total,Math.Max(1,(h-head-reserve)/pitch));
  int first=Math.Min(viewers.Value,total-visible);
  if(total>visible){
   viewers.Value=first;viewers.Maximum=total-1;viewers.LargeChange=visible;
   viewers.SetBounds(x+width-17,y+head,17,Math.Max(58,visible*pitch));width-=22;
  }else viewers.Value=0;
  viewers.Visible=total>visible;
  int start=first*cols,end=Math.Min(n,start+visible*cols);
  string range=total>visible?(start+1)+"–"+end+" of "+n:r.Main;
  Txt(g,"PLEX    /    "+range,x,y+3,Math.Min(215,width-110),23,17,gold);
  Txt(g,r.State+"   "+Clock(2),x+width-110,y+3,110,23,15,mint,true);
  if(headerBase==49){
   if(width>=520)Txt(g,r.Detail,x+220,y+3,width-330,23,14,dim);
   Txt(g,r.Host+inlineStorage,x,y+25,width,21,15,inlineStorage!=""?StorageColor(2):blue);
  }else{
   if(width>=800)Txt(g,r.Detail,x+210,y+3,193,23,14,dim);int offset=width>=800?407:211;
   Txt(g,r.Host+inlineStorage,x+offset,y+3,width-offset-113-(width>=800?101:0),23,15,inlineStorage!=""?StorageColor(2):blue);
  }
  if(width>=800&&headerBase!=49){plexRecoveryBox=new Rectangle(x+width-211,y+3,98,23);Fill(g,C("243448"),plexRecoveryBox.X,plexRecoveryBox.Y,plexRecoveryBox.Width,plexRecoveryBox.Height);Txt(g,"RECOVERY >",plexRecoveryBox.X+5,plexRecoveryBox.Y,plexRecoveryBox.Width-10,23,13,gold);}
  if(showHardware)Txt(g,r.HardwareLine+"  > details",x,y+headerBase,width,19,14,blue); int cell=(width+8)/cols;
  for(int j=start;j<end;j++){
   int row=(j-start)/cols,dy=y+head+pitch*row,dx=x+(j%cols)*cell;
   Fill(g,row%2==0?C("1d2836"):C("121a25"),dx,dy,cell-8,pitch-1);
   Txt(g,(j+1).ToString("00"),dx+2,dy,25,pitch-1,14,gold); PaintPoster(g,j<r.Media.Length?r.Media[j]:null,new Rectangle(dx+28,dy+2,36,pitch-5),gold);
   var playback=j<r.Playback.Length?r.Playback[j]:new Playback();
   int badge=58;Color loc=playback.Location=="LAN"?mint:playback.Location=="REMOTE"?blue:playback.Location=="RELAY"?gold:dim;
   Txt(g,r.Lines[2*j],dx+70,dy+1,Math.Max(1,cell-82-badge),20,16,ink);
   Txt(g,playback.Location,dx+cell-12-badge,dy+1,badge,20,13,loc,true);
   Txt(g,r.Lines[2*j+1],dx+70,dy+20,cell-82,16,14,dim);
   int px=dx+70,usable=cell-82;
   Color playbackColor=playback.Hardware=="HW D+E"||playback.Hardware=="HW encode"||playback.Hardware=="HW decode"?mint:playback.Hardware=="SW video"||playback.Hardware=="HW unknown"?gold:blue;
   string quality=playback.Compact(usable<315);
   Txt(g,quality,px,dy+36,Math.Max(1,usable-43),14,13,playbackColor);
   Txt(g,playback.Percent,px+usable-43,dy+36,43,14,13,ink,true);
   if(usable>0){
    int barY=dy+pitch-4;
    Fill(g,C("374455"),px,barY,usable,4);
    if(!double.IsNaN(playback.Fraction)&&playback.Fraction>0)Fill(g,gold,px,barY,Math.Max(1,(int)(usable*playback.Fraction)),4);
   }
  }
  int top=head+pitch*visible+4;
  Graph(g,2,x,y+top,width,h-top-7,false);
 }
 static int MediaWidth(int width){return Math.Min(Math.Min(360,Math.Max(96,width*40/100)),Math.Max(96,width-205));}
 static void PaintPoster(Graphics g,Poster p,Rectangle rect,Color accent){
  if(rect.Width<1||rect.Height<1)return;
  Fill(g,C("101722"),rect.X,rect.Y,rect.Width,rect.Height);
  if(p!=null&&p.Image!=null)try{
   using(var stream=new MemoryStream(p.Image))using(var pic=Image.FromStream(stream)){
    float ratio=Math.Min((float)rect.Width/pic.Width,(float)rect.Height/pic.Height);
    int w=Math.Max(1,(int)(pic.Width*ratio)),h=Math.Max(1,(int)(pic.Height*ratio));
    g.DrawImage(pic,rect.X+(rect.Width-w)/2,rect.Y+(rect.Height-h)/2,w,h);
   }
   return;
  }catch{}
  using(var pen=new Pen(Color.FromArgb(100,accent)))g.DrawRectangle(pen,rect.X,rect.Y,Math.Max(0,rect.Width-1),Math.Max(0,rect.Height-1));
  if(rect.Width>=22&&rect.Height>=25)Txt(g,"-",rect.X,rect.Y,rect.Width,rect.Height,14,dim,true);
 }
 void RecentPanel(Graphics g,Result r,int x,int y,int w,int h,Color accent){
  Fill(g,C("101722"),x,y,w,h);
  bool compact=w<175;
  string info=r.MediaNote!=""?r.MediaNote:r.Media.Length==0?"No imports":r.Media.Length+" titles";
  if(compact){
   Txt(g,"LAST 72 HOURS",x+5,y+2,w-10,19,13,accent);
   Txt(g,info,x+5,y+21,w-10,19,12,dim);
  }else Txt(g,"LAST 72 HOURS   /   "+info+"  >",x+5,y+2,w-10,22,14,accent);
  int top=compact?42:27;
  if(r.Media.Length==0){Txt(g,"Click for details",x+5,y+top,w-10,22,12,dim);return;}
  int count=Math.Min(3,r.Media.Length);
  int cell=(w-8)/count;
  int ph=Math.Max(1,Math.Min(155,Math.Min(h-top-22,Math.Max(1,cell-5)*3/2)));
  int pw=Math.Max(1,ph*2/3);
  for(int j=0;j<count;j++){
   int left=x+4+j*cell,iw=Math.Min(pw,cell-5);
   PaintPoster(g,r.Media[j],new Rectangle(left+(cell-iw)/2,y+top,iw,ph),accent);
   Txt(g,r.Media[j].Title,left,y+top+ph,cell-2,19,13,ink);
  }
 }
 readonly Rectangle[] upcomingBoxes=new Rectangle[10];
 int UpcomingPreview(Graphics g,int i,Result r,int x,int y,int w,int line){
  int count=Math.Min(r.UpcomingMedia.Length,w>=425?2:1);
  int ph=Math.Max(24,Math.Min(51,line*3-27)),pw=ph*2/3;
  int total=Math.Max(53,count*(pw+9)+8);
  int left=x+w-total,top=y+line+5;
  upcomingBoxes[i]=new Rectangle(left,top,total,line*3+5);
  Fill(g,C("101722"),left,top,total,line*3+5);
  Txt(g,total>=78?"NEXT 14D  >":"NEXT  >",left+3,top,total-6,17,12,tones[i]);
  for(int j=0;j<count;j++){
   int px=left+4+j*(pw+9)+Math.Max(0,(total-count*(pw+9)-2)/2);
   PaintPoster(g,r.UpcomingMedia[j],new Rectangle(px,top+18,pw,ph),tones[i]);
   Txt(g,r.UpcomingMedia[j].Date.ToString("M/d"),px-2,top+18+ph,pw+5,14,11,dim);
  }
  return total+6;
 }
 static Poster[] DemoPosters(string title){
  byte[] bytes;
  using(var b=new Bitmap(80,120))using(var g=Graphics.FromImage(b))using(var m=new MemoryStream()){
   g.Clear(C("294864"));using(var brush=new SolidBrush(gold))g.FillEllipse(brush,10,15,60,60);
   b.Save(m,System.Drawing.Imaging.ImageFormat.Jpeg);bytes=m.ToArray();
  }
  return Enumerable.Range(1,7).Select(n=>new Poster{Title=title+" "+n,Date=DateTime.UtcNow.AddHours(-n),Imports=n,Image=bytes}).ToArray();
 }
 void MediaGallery(int i,bool upcoming=false){
  using(var d=Dialog(i==2?"Plex viewer posters":names[i]+" / Recent downloads"))using(var tick=new Timer{Interval=1000}){
   d.ClientSize=new Size(780,640);
   var heading=Place(d,new Label{ForeColor=tones[i]},17,14,746,32);
   var list=Place(d,new FlowLayoutPanel{BackColor=panel,AutoScroll=true,WrapContents=true,FlowDirection=FlowDirection.LeftToRight},17,49,746,533);
   string signature=null;
   Action refresh=()=>{
    Result r=data[i];var items=upcoming?r.UpcomingMedia:r.Media; if(i>=5&&i<=6)d.Text="Home Lab / "+names[i]+(upcoming?" / Upcoming releases":" / Recent downloads");
    heading.Text=i==2?r.Main+"  /  "+r.State:upcoming?"Upcoming 14 days  /  "+items.Length+" titles"+(r.UpcomingNote==""?"":"  /  "+r.UpcomingNote):"Imported in the last 72 hours  /  "+items.Length+" titles"+(r.MediaNote==""?"":"  /  "+r.MediaNote);
    string next=upcoming.ToString()+String.Join("|",items.Select(p=>p.Title+";"+p.Note+";"+p.Date.Ticks+";"+p.Imports+";"+(p.Image==null?0:p.Image.Length)))+(i==2?String.Join("|",r.Lines)+String.Join("|",r.Playback.Select(p=>p.Detail)):"");
    if(signature==next)return;signature=next;
    int scroll=-list.AutoScrollPosition.Y;
    list.SuspendLayout();
    foreach(Control old in list.Controls.Cast<Control>().ToArray())old.Dispose();
    if(items.Length==0)list.Controls.Add(new Label{Text=i==2?"No active streams":upcoming?(r.UpcomingNote!=""?r.UpcomingNote:"No releases in the next 14 days."):r.MediaNote!=""?r.MediaNote:"No completed imports in the last 72 hours.",AutoSize=true,ForeColor=dim,Margin=new Padding(12)});
    for(int j=0;j<items.Length;j++){
     var p=items[j];var card=new Panel{Width=342,Height=168,BackColor=C("1d2836"),Margin=new Padding(7)};
     var picture=new PictureBox{Location=new Point(6,6),Size=new Size(100,150)};
     picture.Paint+=(sender,e)=>PaintPoster(e.Graphics,p,new Rectangle(0,0,100,150),tones[i]);card.Controls.Add(picture);
     var label=new Label{Location=new Point(114,7),Size=new Size(222,49),ForeColor=ink,Text=i==2&&2*j<r.Lines.Length?r.Lines[2*j]:p.Title};
     card.Controls.Add(label);
     card.Controls.Add(new Label{Location=new Point(114,58),Size=new Size(222,100),ForeColor=dim,Text=i==2&&2*j+1<r.Lines.Length?r.Lines[2*j+1]+(j<r.Playback.Length?"\r\n"+r.Playback[j].Detail:""):upcoming?p.Date.ToString("ddd MMM dd")+"\r\n"+p.Note:p.Date.ToLocalTime().ToString("MMM dd  HH:mm")+"  /  "+p.Imports+" import"+(p.Imports==1?"":"s")+"\r\n"+p.Note});
     list.Controls.Add(card);
    }
    list.ResumeLayout();list.AutoScrollPosition=new Point(0,scroll);
   };
   refresh();tick.Tick+=(sender,e)=>refresh();tick.Start();
   if(i>=5&&i<=6){ActionButton(d,"Recent downloads",17,592,()=>{upcoming=false;signature=null;refresh();}); ActionButton(d,"Upcoming releases",177,592,()=>{upcoming=true;signature=null;refresh();});} ActionButton(d,"Close",623,592,()=>d.Close());d.ShowDialog(this);
  }
 }
 Rectangle plexRecoveryBox;
 void InitDashboard(){
  Controls.Add(viewers);
  viewers.ValueChanged+=(s,e)=>Invalidate(boxes[2]);
  MouseWheel+=(s,e)=>{
   if(viewers.Visible&&boxes[2].Contains(e.Location))
    viewers.Value=Math.Max(0,Math.Min(viewers.Maximum-viewers.LargeChange+1,viewers.Value-Math.Sign(e.Delta)));
  };
  Disposed+=(s,e)=>tray.Dispose();
  timer.Tick+=(s,e)=>{Poll(false);Invalidate();};
  MouseMove+=(s,e)=>{int nav=Array.FindIndex(railBoxes,b=>b.Contains(e.Location));if(nav!=railHover){railHover=nav;Invalidate();}int n=Array.FindIndex(boxes,b=>b.Contains(e.Location));if(hover!=n){hover=n;Cursor=n<0&&nav<0?Cursors.Default:Cursors.Hand;Invalidate();}else Cursor=n<0&&nav<0?Cursors.Default:Cursors.Hand;};
  MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left&&RailClick(e.Location))return;
   int i=Array.FindIndex(boxes,b=>b.Contains(e.Location)); if(i==10||i==11){int host=i==10?2:7;if(e.Button==MouseButtons.Right)StorageSetup(host);else StorageDetails(host);return;}
   if(i==2&&e.Button==MouseButtons.Left&&plexRecoveryBox.Contains(e.Location)){PlexRecovery();return;}if(i==12)Options();else if(i==8){if(e.Button==MouseButtons.Right||String.IsNullOrEmpty(cfg[8].Url))WeatherSetup();else Details(8);}else if(i>=0){if(cfg[i].Url==""||e.Button==MouseButtons.Right)Setup(i);else if(i>=5&&i<=6&&data[i].Ok&&upcomingBoxes[i].Contains(e.Location))MediaGallery(i,true);else if(i>=5&&i<=6&&data[i].Ok&&mediaBoxes[i].Contains(e.Location))MediaGallery(i);else Details(i);}
  };
 }
 void StartBoard(){
  if(File.Exists(pref))try{
   var v=File.ReadAllLines(pref);var ids=v[3].Split(',').Select(int.Parse).Distinct().ToList();
   if(ids.All(i=>i>=0&&i<12)&&rates.Contains(int.Parse(v[0]))){
    seconds=ReadSeconds(v);if((v.Length<5||v[4].Split(',').Length==7)&&!ids.Contains(7))ids.Add(7);if((v.Length<5||v[4].Split(',').Length<9)&&!ids.Contains(8))ids.Add(8);if((v.Length<5||v[4].Split(',').Length<10)&&!ids.Contains(9))ids.Add(9);if(v.Length<5||v[4].Split(',').Length<12){if(!ids.Contains(10))ids.Add(10);if(!ids.Contains(11))ids.Add(11);}order=ids;sound=v[1]=="True";popup=v[2]=="True";
   }
  }catch{MessageBox.Show("Dashboard settings unreadable. Using defaults.");}
  LoadStorage();tray.Visible=popup;timer.Start();RefreshAll();
 }
 int Period(int i){return seconds[i];}
 void ResetPanel(int i){
  plots[i].Clear();history[i].Clear();latency[i]=0;last[i]=due[i]=DateTime.MinValue;misses[i]=0;alarm[i]=false;
  data[i]=new Result("CHECK","Checking…","");
 }
 void RefreshAll(){Poll(true);Invalidate();}
 void Poll(bool force){
  for(int i=0;i<10;i++)if(!polling[i]&&data[i].State!="AUTH"&&(force||DateTime.UtcNow>=due[i])){
   if(i==8&&last[i]!=DateTime.MinValue&&DateTime.UtcNow<last[i].AddSeconds(60))continue; if(String.IsNullOrEmpty(cfg[i].Url)){data[i]=new Result("SETUP",i==8?"Add weather locations":"Add connection","Click to configure");continue;}
   Fetch(i,cfg[i]);
  }
  PollStorage(force);
 }
 async void Fetch(int i,Station a){
  polling[i]=true;var watch=System.Diagnostics.Stopwatch.StartNew();var start=DateTime.UtcNow;
  Result r;
  try{r=await Task.Run(()=>Probe.Check(i,a));}
  catch{r=new Result("ERROR","Check failed","Unexpected service response");}
  polling[i]=false;
  if(IsDisposed||cfg[i]!=a)return;
  if(i==9)UpsTransition(data[i].State,r);data[i]=r;last[i]=DateTime.UtcNow;
  RecordDuration(i,(int)watch.ElapsedMilliseconds);
  due[i]=start.AddSeconds(Period(i));
  if(due[i]<=last[i]||!r.Ok)due[i]=last[i].AddSeconds(Math.Max(Period(i),r.Ok?1:10));
  if(r.Ok)misses[i]=0;else misses[i]++;
  bool down=misses[i]>=2||r.State=="AUTH";
  if(down!=alarm[i]&&(down||r.Ok)){
   alarm[i]=down;string msg=names[i]+(down?" unavailable • "+r.Main:" recovered");
   events.Insert(0,DateTime.Now.ToString("MMM dd HH:mm:ss")+"   "+msg);
   if(events.Count>100)events.RemoveAt(100);
   if(popup)tray.ShowBalloonTip(5000,"Home Lab Community",msg,down?ToolTipIcon.Warning:ToolTipIcon.Info);
   if(sound&&down)SystemSounds.Exclamation.Play();
  }
  var points=plots[i];points.Add(new PointSample{Time=last[i],A=r.A,B=r.B});
  if(points.Count>360)points.RemoveAt(0);Invalidate();
 }
 string Clock(int i){
  if(data[i].State=="AUTH")return "Paused";
  if(polling[i])return "Checking";
  if(last[i]==DateTime.MinValue)return "";
  return Math.Max(0,Math.Ceiling((due[i]-DateTime.UtcNow).TotalSeconds))+"s";
 }
 void RecordDuration(int i,int ms){
  latency[i]=ms;
  var checks=history[i];checks.Add(ms);
  if(checks.Count>40)checks.RemoveRange(0,checks.Count-40);
 }
 void Graph(Graphics g,int i,int x,int y,int w,int h,bool full){
  var points=plots[i];var checks=history[i];
  if(points.Count==0||h<12)return;
  bool dual=(i>=1&&i<=3)||i==7||i==9;
  Color second=i==2?mint:gold;
  w=(w-16)/2;
  if(w<80)return;
  int lineX=x+w+16;
  int max=checks.Count==0?1:Math.Max(1,checks.Max());
  if(full||h>=37){
   int label=full?24:17;
   Txt(g,"Check time   /   "+latency[i]+" ms",x,y,w,label,full?16:14,dim);
   if(dual&&w>=196){
    Txt(g,units[i].Split('/')[0],lineX,y,w/2,label,full?16:14,tones[i]);
    Txt(g,units[i].Split('/')[1],lineX+w/2,y,w/2,label,full?16:14,second);
   }else Txt(g,units[i],lineX,y,w,label,full?16:14,dim);
   y+=label+4;h-=label+4;
  }
  DateTime end=points.Last().Time;
  double span=Math.Max(Period(i)*8,(end-points.First().Time).TotalSeconds);
  if(full){
   h-=29;
   Txt(g,"Last 40 checks",x,y+h+4,w/2,23,14,dim);
   Txt(g,"Peak "+max+" ms",x+w/2,y+h+4,w/2,23,14,dim,true);
   Txt(g,end.AddSeconds(-span).ToLocalTime().ToString("HH:mm:ss"),lineX,y+h+4,w/2,23,14,dim);
   Txt(g,end.ToLocalTime().ToString("HH:mm:ss"),lineX+w/2,y+h+4,w/2,23,14,dim,true);
  }
  Fill(g,C("101722"),x,y-2,w,h+5);
  Fill(g,C("101722"),lineX,y-2,w,h+5);
  Fill(g,C("435369"),x+w+7,y,1,h+1);
  for(int j=0;j<40;j++){
   int k=j+checks.Count-40;
   int bh=k<0?2:Math.Max(3,(int)(h*.8*checks[k]/max)+1);
   int l=w*j/40,r=w*(j+1)/40;
   Fill(g,k<0?C("344153"):tones[i],x+l,y+h+1-bh,Math.Max(1,r-l-(w>=320?2:1)),bh);
  }
  x=lineX;
  for(int k=0;k<=4;k++)Fill(g,C("293546"),x,y+h*k/4,w,1);
  double peak=Math.Max(1,points.SelectMany(p=>dual?new[]{p.A,p.B}:new[]{p.A}).Where(n=>!double.IsNaN(n)).DefaultIfEmpty(0).Max());
  for(int j=0;j<(dual?2:1);j++)using(var pen=new Pen(j==0?tones[i]:second,2)){
   if(j==1)pen.DashStyle=DashStyle.Dash;
   PointF? prev=null;
   foreach(var p in points){
    double n=j==0?p.A:p.B;
    if(double.IsNaN(n)){prev=null;continue;}
    var pt=new PointF((float)(x+w-2-(w-4)*(points.Last().Time-p.Time).TotalSeconds/span),(float)(y+h-h*Math.Min(1,Math.Max(0,n/peak))));
    if(prev.HasValue)g.DrawLine(pen,prev.Value,pt);else Fill(g,pen.Color,(int)pt.X-2,(int)pt.Y-2,4,4);
    prev=pt;
   }
  }
 }
 protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);ModernPaint(e.Graphics);}
 Form Dialog(string title){
  return new DarkCaptionForm{Text="Home Lab   /   "+title,ClientSize=new Size(730,550),BackColor=bg,ForeColor=ink,Font=new Font("Segoe UI",10),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog};
 }
 T Place<T>(Form f,T ctl,int x,int y,int w,int h)where T:Control{
  ctl.SetBounds(x,y,w,h);f.Controls.Add(ctl);return ctl;
 }
 Button ActionButton(Form f,string label,int x,int y,Action click){
  var b=Place(f,new Button{Text=label,BackColor=C("263746"),FlatStyle=FlatStyle.Flat,ForeColor=ink},x,y,140,36);
  b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=C("334b60");b.Cursor=Cursors.Hand;b.Click+=(s,e)=>click();return b;
 }
 static string[] PlexDetailLines(Result r){
  var lines=new List<string>();
  for(int j=0;j<r.Lines.Length/2;j++){
   lines.Add(r.Lines[2*j]);lines.Add(r.Lines[2*j+1]);
   if(j<r.Playback.Length)lines.Add(r.Playback[j].Detail);
   lines.Add("");
  }
  return lines.ToArray();
 }
 void Details(int i){
  using(var d=Dialog(names[i]))using(var tick=new Timer{Interval=1000}){
   if(i==2)d.ClientSize=new Size(730,600);
   var header=Place(d,new Label{ForeColor=tones[i]},17,14,698,30);
   var chart=Place(d,new PictureBox{BackColor=panel},17,48,696,148);
   chart.Paint+=(s,e)=>ModernChart(e.Graphics,i,12,4,672,140,true);
   var body=Place(d,new TextBox{Multiline=true,ReadOnly=true,BackColor=panel,ForeColor=ink,BorderStyle=BorderStyle.None,ScrollBars=ScrollBars.Vertical},17,207,696,280);
   Action update=()=>{
    var r=data[i];header.Text=names[i]+"    /    "+r.State+"     •     Last check "+(last[i]==DateTime.MinValue?"—":last[i].ToLocalTime().ToString("HH:mm:ss"))+"     /     "+Clock(i)+"     •     "+Period(i)+"s interval";
    string note=i==1&&r.Next.Contains("403")?"\r\nRequired privilege     REST API - /api/v2/status/interfaces GET":i>=5&&i<=6?"\r\nNEXT 14 DAYS    /    Calendar refresh every 15 minutes":"";
    string value="Bars show the last 40 check times in ms    /    Lines show service readings\r\n"+r.Main+"     /     "+latency[i]+" ms\r\n"+r.Detail+"\r\n"+(i==2?r.HostInfo:i>=5&&i<=6?"":r.Next)+note+"\r\n\r\n"+String.Join("\r\n",i==2?PlexDetailLines(r):r.Lines);
    if(body.Text!=value)body.Text=value;chart.Invalidate();
   };
   update();tick.Tick+=(s,e)=>update();tick.Start();
   if(i==2){ActionButton(d,"Plex recovery",17,500,()=>PlexRecovery());ActionButton(d,"Storage health",177,500,()=>StorageDetails(2));}if(i==7)ActionButton(d,"Storage health",337,500,()=>StorageDetails(7));
   ActionButton(d,i==8?"Weather locations":"Connection",17,i==2?550:500,()=>{d.Close();Setup(i);});
   ActionButton(d,"Refresh settings",177,i==2?550:500,()=>{d.Close();Options(i);});
   if(i==2||i>=5&&i<=6)ActionButton(d,i==2?"Viewer posters":"72h downloads",337,i==2?550:500,()=>MediaGallery(i)); ActionButton(d,"Close",573,i==2?550:500,()=>d.Close());d.ShowDialog(this);
  }
 }
 void Options(int selected=-1,bool preview=false){
  using(var d=Dialog("Dashboard settings")){d.ClientSize=new Size(730,750);
   Place(d,new Label{Text="VISIBLE PANELS    /    Hidden services still run",ForeColor=blue},18,16,335,26);
   var list=Place(d,new CheckedListBox{BackColor=panel,ForeColor=ink,CheckOnClick=true,BorderStyle=BorderStyle.None},18,50,311,244);
   foreach(int i in order.Concat(Enumerable.Range(0,12).Except(order)))list.Items.Add(PanelNames[i],order.Contains(i));
   Action<int> move=delta=>{
    int k=list.SelectedIndex,j=k+delta;if(k<0||j<0||j>=12)return;
    bool check=list.GetItemChecked(k);var item=list.Items[k];list.Items.RemoveAt(k);list.Items.Insert(j,item);list.SetItemChecked(j,check);list.SelectedIndex=j;
   };
   ActionButton(d,"Move up",18,300,()=>move(-1));ActionButton(d,"Move down",186,300,()=>move(1));
   Place(d,new Label{Text="REFRESH   /   2–3,600 seconds per service",ForeColor=mint},355,16,370,26);
   var inputs=new NumericUpDown[12];
   for(int j=0;j<12;j++){
    int i=j,y=48+j*37;
    Place(d,new Label{Text=PanelNames[i],ForeColor=i==selected?gold:ink},355,y+3,142,27);
    var box=inputs[i]=Place(d,new NumericUpDown{Minimum=i==8?300:i>=10?15:2,Maximum=3600,Value=seconds[i],BackColor=panel,ForeColor=ink,TextAlign=HorizontalAlignment.Right},500,y,96,28);
    var hint=Place(d,new Label{ForeColor=dim},609,y+3,110,26);
    Action update=()=>{int n=(int)box.Value;hint.Text=n<60?n+" sec":n/60+" min "+(n%60==0?"":n%60+"s");};
    update();box.ValueChanged+=(sender,args)=>update();
   }
   if(selected>=0)d.Shown+=(sender,args)=>{inputs[selected].Focus();inputs[selected].Select(0,inputs[selected].Text.Length);};
   var audio=Place(d,new CheckBox{Text="Play sound on outage",Checked=sound},18,344,325,29);
   var notify=Place(d,new CheckBox{Text="Windows outage and recovery alerts",Checked=popup},18,375,335,29);
   Place(d,new Label{Text="UniFi device stats cache for 60 seconds.\r\nRelease calendars cache for 15 minutes.\r\nWeather: Open-Meteo, 5 min minimum.",ForeColor=dim},355,493,370,60);
   Place(d,new Label{Text="SESSION EVENTS    /    Two failed checks or an authentication failure",ForeColor=gold},18,558,689,25);
   Place(d,new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,BackColor=panel,ForeColor=ink,Text=events.Count>0?String.Join("\r\n",events):"No outages recorded"},18,586,695,88);
   ActionButton(d,"Refresh now",18,694,()=>{RefreshAll();d.Close();});
   ActionButton(d,"Save",573,694,()=>{
    var ids=list.CheckedItems.Cast<string>().Select(n=>Array.IndexOf(PanelNames,n)).ToList();
    var values=inputs.Select(box=>(int)box.Value).ToArray();if(ids.Count==0){MessageBox.Show("Select at least one panel.");return;}
    try{
     Directory.CreateDirectory(Path.GetDirectoryName(pref));
     File.WriteAllLines(pref+".tmp",Preferences(values,audio.Checked,notify.Checked,ids));if(File.Exists(pref))File.Replace(pref+".tmp",pref,null);else File.Move(pref+".tmp",pref);
    }catch{MessageBox.Show("Could not save dashboard preferences.");return;}
    order=ids;ApplyTimes(values);seconds[10]=values[10];seconds[11]=values[11];storageDue[2]=storageDue[7]=DateTime.MinValue;sound=audio.Checked;popup=notify.Checked;tray.Visible=popup;d.Close();Poll(false);Invalidate();
   });if(preview){d.StartPosition=FormStartPosition.Manual;d.Location=new Point(-20000,-20000);d.ShowInTaskbar=false;d.Show();using(var b=new Bitmap(d.Width,d.Height)){d.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save("SettingsTest.png");}return;}d.ShowDialog(this);
  }
 }
 void Exercise(){ StorageReading.Tests(); Probe.PosterTests(); Probe.PlaybackTests(); Probe.ExtrasTests(); Probe.SecondaryTests(); data[8]=Probe.WeatherTests(); PlexControlClient.Tests();data[9]=Probe.UpsTests();
  Options(2,true);var baseline=(int[])seconds.Clone();
  if(!ReadSeconds(new[]{"5","True","True","0,1,2"}).SequenceEqual(baseline)||ReadSeconds(new[]{"5","True","True","0,1,2","2,3,4,5,6,7,8"}).Length!=12||ReadSeconds(new[]{"5","True","True","0,1,2","2,3,4,5,6,7,8,9"})[8]!=600)throw new Exception("Legacy preferences");
  var timings=new[]{2,3600,7,11,31,61,93,10,900,12,60,60};
  string temp=Path.GetTempFileName();
  try{
   File.WriteAllLines(temp,Preferences(timings,false,true,new List<int>{6,4,0}));
   ApplyTimes(ReadSeconds(File.ReadAllLines(temp)));
   if(!seconds.SequenceEqual(timings))throw new Exception("Settings reload");
   due[1]=DateTime.UtcNow.AddSeconds(100);var oldDue=due[1];
   timings[2]=8;ApplyTimes(timings);
   if(due[1]!=oldDue||Period(2)!=8)throw new Exception("Independent intervals");
  }finally{File.Delete(temp);ApplyTimes(baseline);}
  var original=data[0];for(int n=1;n<=45;n++)RecordDuration(0,n);if(history[0].Count!=40||history[0][0]!=6||history[0][39]!=45)throw new Exception("Timing window");ResetPanel(0);data[0]=original;if(history[0].Count!=0)throw new Exception("Timing reset");history[0].AddRange(Enumerable.Range(1,40));for(int i=0;i<10;i++)latency[i]=history[i].Last();var c=new Cache();var t=DateTime.UtcNow;
  var many=Probe.Streams("<MediaContainer>"+String.Concat(Enumerable.Range(1,25).Select(n=>"<Video type='movie' title='Movie "+n+"'><User title='User"+n+"'/></Video>"))+"</MediaContainer>");
  if(many.A!=25||many.Lines.Length!=50||many.Next!=""||!many.Lines[48].Contains("User25")||!many.Lines[48].Contains("Movie 25"))throw new Exception("Plex stack");
  using(var sample=new Bitmap(1840,1160))using(var canvas=Graphics.FromImage(sample)){
   foreach(int count in new[]{3,5,9,12,25,3}){
    var batch=new Result("ONLINE","Sessions","Testing"){Lines=many.Lines.Take(count*2).ToArray()};
    PlexRows(canvas,batch,0,0,1725,240);
    if(count<=6&&viewers.Value!=0)throw new Exception("Scroll reset");
    if(count==25){viewers.Value=viewers.Maximum-viewers.LargeChange+1;PlexRows(canvas,batch,0,0,1725,240);if(viewers.Value!=9-viewers.LargeChange)throw new Exception("Last viewer "+viewers.Value+" "+viewers.Maximum+" "+viewers.LargeChange);}
   }
  }
  using(var bitmap=new Bitmap(350,130))using(var g=Graphics.FromImage(bitmap)){PlexRows(g,many,0,0,345,127); viewers.Value=24;PlexRows(g,many,0,0,345,127);if(viewers.Value!=24)throw new Exception("Scroll");viewers.Value=0;} Probe.Traffic(c,data[1],"{\"data\":[{\"descr\":\"WAN\",\"inbytes\":0,\"outbytes\":0}]}",t);
  Probe.Traffic(c,data[1],"{\"data\":[{\"descr\":\"WAN\",\"inbytes\":5000000,\"outbytes\":1250000}]}",t.AddSeconds(2));
  if(data[1].A!=20||data[1].B!=5)throw new Exception("Traffic");
  data[1].Main+="   /   "+Probe.Fahrenheit("45");
  data[2]=Probe.Streams("<MediaContainer><Video type='movie'><Player title='TV'/><TranscodeSession videoDecision='transcode'/></Video></MediaContainer>");
  data[4]=Probe.Downloads("{\"queue\":{\"status\":\"Downloading\",\"speed\":\"22 M\",\"noofslots\":1,\"mb\":200,\"mbleft\":50,\"kbpersec\":22000,\"timeleft\":\"00:03:00\"}}");
  if(data[2].B!=1||data[4].B!=75)throw new Exception("Playback/queue");
  data[2]=Probe.Streams("<MediaContainer>"+String.Concat(Enumerable.Range(1,5).Select(n=>"<Video type='episode' title='Pilot' grandparentTitle='Sample show' parentIndex='2' index='3' duration='3600000' viewOffset='"+(n*430000)+"'><Media videoResolution='"+(n%2==0?"4k":"1080")+"' videoCodec='hevc' bitrate='12500'/><User title='Viewer "+n+"'/><Player title='Roku TV' state='playing'/>"+(n%2==0?"<TranscodeSession videoDecision='transcode' width='1920' height='1080' bitrate='4500' videoCodec='h264' transcodeHwDecoding='vaapi' transcodeHwEncoding='vaapi'/>":"")+"</Video>"))+"</MediaContainer>");
  if(Probe.Fahrenheit("45")!="113 °F"||Probe.Fahrenheit("—")!="Temp —")throw new Exception("Conversion");
  string tempReading=Probe.CpuTemp("{\"Children\":[{\"SensorId\":\"/intelcpu/0/temperature/1\",\"Text\":\"CPU Package\",\"Value\":\"50 °C\"}]}");
  Probe.HostSummary(data[2],"<MediaContainer><StatisticsResources at='5' hostCpuUtilization='23' hostMemoryUtilization='40'/><StatisticsResources at='1' hostCpuUtilization='2'/></MediaContainer>",tempReading,"");
  if(!data[2].Host.Contains("23%")||!data[2].Host.Contains("40%")||!data[2].Host.Contains("122 °F"))throw new Exception("Host stats");
  var idle=Probe.Streams("<MediaContainer/>");Probe.HostSummary(idle,"","Temp —","HTTP 403");
  if(!idle.Ok||!idle.Next.Contains("CPU")||!idle.HostInfo.Contains("403"))throw new Exception("Idle stats");
  if(!data[2].Lines[0].Contains("S02E03"))throw new Exception("Episode");
  data[2].HardwareLine="GPU 32%  /  104 F  /  VRAM 20%  /  CPU clk 4400 MHz  /  Fan 1042 RPM  /  Disk 95 F"; for(int j=0;j<data[2].Playback.Length;j++)data[2].Playback[j].Location=j%2==0?"LAN":"REMOTE"; data[5].UpcomingMedia=DemoPosters("Upcoming TV"); data[6].UpcomingMedia=DemoPosters("Upcoming movie"); data[5].Media=DemoPosters("Sample TV");data[6].Media=DemoPosters("Sample movie"); foreach(var p in data[2].Media)p.Image=DemoPosters("Sample")[0].Image; data[5].Ok=data[6].Ok=true; data[6].Next=Probe.Releases(6,"[{\"title\":\"Sample\",\"digitalRelease\":\"2026-12-25\"}]",new DateTime(2026,12,22))[0];
  if(!data[6].Next.Contains("Sample"))throw new Exception("Calendar");
  data[7]=Probe.SecondaryStats("{\"schema\":\"homelabcommunity-secondary-v1\",\"cpuPercent\":17,\"ramPercent\":42,\"uptimeSeconds\":90061,\"volumes\":[{\"name\":\"C:\",\"sizeBytes\":107374182400,\"freeBytes\":53687091200}],\"hardware\":null}",true);
  for(int i=0;i<10;i++){
   last[i]=t;due[i]=t.AddSeconds(Period(i));
   for(int j=0;j<40;j++)plots[i].Add(new PointSample{Time=t.AddSeconds((j-39)*Period(i)),A=10+5*Math.Sin(j*.4)+j%4,B=2+j%3});
   using(var img=new Bitmap(696,148))using(var g=Graphics.FromImage(img)){
    Graph(g,i,12,4,672,140,true);
    for(int yy=33;yy<117;yy++)if(img.GetPixel(344,yy).A!=0||img.GetPixel(352,yy).A!=0)throw new Exception("Chart overlap");
   }
  }
 }
}
