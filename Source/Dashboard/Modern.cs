using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;

partial class Lab {
 readonly Rectangle[] mediaBoxes=new Rectangle[10];
 static GraphicsPath RoundPath(RectangleF r,float radius){
  var p=new GraphicsPath();float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
  if(d<2){p.AddRectangle(r);return p;}
  p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 static void Round(Graphics g,Rectangle r,int radius,Color fill,Color? border=null){
  if(r.Width<=0||r.Height<=0)return;
  using(var path=RoundPath(r,radius))using(var brush=new SolidBrush(fill)){
   g.FillPath(brush,path);
   if(border.HasValue)using(var pen=new Pen(border.Value))g.DrawPath(pen,path);
  }
 }
 static void BTxt(Graphics g,string text,int x,int y,int w,int h,int size,Color color,bool right=false,bool bold=false){
  if(w<=0||h<=0)return;
  using(var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
   TextRenderer.DrawText(g,text??"",f,new Rectangle(x,y,w,h),color,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|(right?TextFormatFlags.Right:TextFormatFlags.Left));
 }
 static void Dot(Graphics g,Color c,int x,int y,int d=7){using(var b=new SolidBrush(c))g.FillEllipse(b,x,y,d,d);}
 static Color StateColor(string state){return state=="ONLINE"?mint:state=="SETUP"||state=="CHECK"?dim:gold;}
 void CardHeader(Graphics g,string name,string state,string clock,int x,int y,int w,Color accent){
  string status=state=="ONLINE"?"Online":state=="SETUP"?"Setup":state=="CHECK"?"Checking":state=="AUTH"?"Auth":state=="REVIEW"?"Review":state;
  string statusText=status+(String.IsNullOrEmpty(clock)?"":" · "+clock);int sw;using(var font=new Font("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Pixel))sw=Math.Min(w/2,TextRenderer.MeasureText(statusText,font).Width+18);
  Round(g,new Rectangle(x,y+5,5,12),2,accent);BTxt(g,name.ToUpperInvariant(),x+11,y,w-sw-19,22,w<300?12:15,accent,false,true);
  Dot(g,StateColor(state),x+w-sw,y+8,7);
  BTxt(g,statusText,x+w-sw+12,y,sw-12,22,12,StateColor(state),true);
 }
 static void Track(Graphics g,int x,int y,int w,int h,double fraction,Color color){
  if(w<=0||h<=0)return;
  Round(g,new Rectangle(x,y,w,h),h/2,C("2a3948"));
  if(!double.IsNaN(fraction)&&fraction>0)Round(g,new Rectangle(x,y,Math.Max(2,(int)(w*Math.Min(1,fraction))),h),h/2,color);
 }
 class LayoutRow{public List<int> Items=new List<int>();public int Used;public bool PlexWide;public bool Storage;}
 List<LayoutRow> Rows(int columns,int height){
  var result=new List<LayoutRow>();var row=new LayoutRow();
  Action flush=()=>{if(row.Items.Count>0){result.Add(row);row=new LayoutRow();}};
  for(int k=0;k<order.Count;k++){
   int i=order[k];
   bool pair=i==10&&k+1<order.Count&&order[k+1]==11;
   if(pair){flush();row.Items.Add(10);row.Items.Add(11);row.Storage=true;row.Used=columns;flush();k++;continue;}
   int span=i==2&&data[2].Lines.Length>=6&&(columns==3||height>=1000)?2:1;
   if(row.Used+span>columns)flush();
   row.Items.Add(i);row.Used+=span;row.PlexWide|=span==2;row.Storage|=i==10||i==11;
   if(row.Used>=columns)flush();
  }
  flush();return result;
 }
 void ModernPaint(Graphics g){
  int W=ClientSize.Width,H=ClientSize.Height;if(W<400||H<400)return;
  g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(bg);
  int rail=W>=1100?100:56,margin=14,pad=rail+margin+10,gap=10,head=82,foot=31;
  int usable=W-pad-margin;
  int columns=usable>=1360||(usable>=1200&&W>H*1.36)?3:2;
  var rows=Rows(columns,H);
  int online=PanelOnline(),unset=PanelUnset(),reviews=12-online-unset;
  PaintFrame(g,W,H,rail,pad,margin,head,foot);
  int tw=W<1000?98:136, timeX=W-margin-tw;
  BTxt(g,DateTime.Now.ToString("HH:mm:ss"),timeX,32,tw,28,23,ink,true,true);
  BTxt(g,"AUTO REFRESH",timeX,57,tw,16,10,mint,true,true);
  int sumW=Math.Min(360,Math.Max(170,W-pad-tw-325)),sumX=timeX-12-sumW;
  int titleW=Math.Max(100,sumX-pad-8);
  BTxt(g,"HOME LAB / COMMUNITY",pad,29,titleW,29,titleW<265?17:24,gold,false,true);
  BTxt(g,"COMMUNITY EDITION 1.0",pad,58,titleW,15,10,blue,false,true);
  boxes[12]=new Rectangle(sumX,36,sumW,34);
  Round(g,boxes[12],9,hover==12?C("263848"):panel,C("334051"));
  int seg=(sumW-15)/3;int bx=sumX+5;
  Dot(g,mint,bx+1,49,6);BTxt(g,online+(sumW<230?" up":" online"),bx+12,37,seg-10,31,12,mint);
  bx+=seg;Dot(g,gold,bx+1,49,6);BTxt(g,reviews+(sumW<230?" rev":" review"),bx+12,37,seg-10,31,12,gold);
  bx+=seg;BTxt(g,unset+" setup",bx+2,37,sumX+sumW-bx-5,31,12,dim,true);
  if(rows.Count==0)return;
  Array.Clear(boxes,0,12);Array.Clear(mediaBoxes,0,mediaBoxes.Length);Array.Clear(upcomingBoxes,0,upcomingBoxes.Length);
  plexRecoveryBox=Rectangle.Empty;if(!order.Contains(2)||!data[2].Ok){viewers.Visible=false;viewers.Value=0;}
  int avail=H-head-foot-gap*(rows.Count-1),y=head;
  var weights=rows.Select(r=>r.PlexWide?1.43:r.Storage?1.25:1.0).ToArray();
  double total=weights.Sum();int prev=0;double accumulated=0;
  for(int rowIndex=0;rowIndex<rows.Count;rowIndex++){
   var r=rows[rowIndex];accumulated+=weights[rowIndex];int bottom=(int)Math.Round(avail*accumulated/total);int h=bottom-prev;prev=bottom;
   int used=0,inner=W-pad-margin,cellCount=r.Used;int count=r.Items.Count;
   for(int j=0;j<count;j++){
    int i=r.Items[j];int span=r.PlexWide&&i==2?2:1;
    if(r.Storage&&count==2&&r.Items[0]==10&&r.Items[1]==11){cellCount=2;span=1;}
    int x=pad+(inner+gap)*used/cellCount;used+=span;
    int right=pad+(inner+gap)*used/cellCount-gap;
    Rectangle box=new Rectangle(x,y,right-x,h);boxes[i]=box;
    Round(g,box,13,hover==i?C("202c3a"):panel,C("2e3a49"));
    var clip=g.Save();g.SetClip(Rectangle.Inflate(box,-1,-1));
    int inset=box.Width<340?10:15;
    int ix=x+inset,iy=y+8,iw=box.Width-inset*2,ih=box.Height-16;
    if(i==10||i==11)ModernStorage(g,i==10?2:7,ix,iy,iw,ih,tones[i]);
    else if(i==2&&data[i].Ok)ModernPlex(g,data[i],ix,iy,iw,ih);
    else if(i==8)ModernWeather(g,data[i],ix,iy,iw,ih);
    else ModernService(g,i,ix,iy,iw,ih);
    g.Restore(clip);
   }
   y+=h+gap;
  }
  BTxt(g,"Click a card for details  ·  Right-click to configure",pad,H-foot+4,Math.Max(1,W-pad-410),20,12,dim);
  BTxt(g,"F5 Refresh     F11 Full screen     Click summary for settings",W-410,H-foot+4,394,20,12,dim,true);
 }
 void ModernService(Graphics g,int i,int x,int y,int w,int h){
  var r=data[i];Color accent=tones[i];
  CardHeader(g,i==7?HostLabel(7):names[i],r.State,Clock(i),x,y,w,accent);
  int tw=w,mediaW=0;int contentTop=25;
  if(i>=5&&i<=6&&r.Ok&&(r.Media.Length>0||r.UpcomingMedia.Length>0)&&w>=290){
   mediaW=Math.Min(250,Math.Max(105,w*41/100));tw=w-mediaW-12;
   mediaBoxes[i]=new Rectangle(x+tw+12,y+contentTop,mediaW,Math.Max(1,h-contentTop));
   ModernMedia(g,i,r,x+tw+12,y+contentTop,mediaW,h-contentTop,accent);
  }
  int mainH=h>=155?34:h>=108?28:23;
  int mainSize=h>=155?(tw>=480?30:22):h>=108?(tw>=400?23:18):16;
  int line=h>=145?19:16;
  string main=r.Main;
  if(i>=5&&i<=6&&r.Ok)main=main.Replace("Connected   /   ","");
  int nextWidth=tw;
  if(i==2&&!r.Ok&&cfg[2].Url!=""&&tw>240){
   plexRecoveryBox=new Rectangle(x+tw-104,y+contentTop,104,24);Round(g,plexRecoveryBox,6,C("293d4f"));BTxt(g,"Recovery  ›",plexRecoveryBox.X+7,plexRecoveryBox.Y,90,24,12,accent,true,true);nextWidth-=110;
  }
  BTxt(g,main,x,y+contentTop,nextWidth,mainH,mainSize,accent,false,true);
  BTxt(g,r.Detail,x,y+contentTop+mainH,tw,line,h>=150?14:12,dim);
  int top=contentTop+mainH+line;
  if(r.Next!=""&&h>=95){BTxt(g,r.Next,x,y+top,tw,line,h>=150?13:12,ink);top+=line;}
  if(i>=5&&i<=6&&r.Ok&&r.UpcomingMedia.Length>0&&mediaW==0&&h>=150&&tw>=360){
   upcomingBoxes[i]=new Rectangle(x+tw-105,y+contentTop,105,30);BTxt(g,"Upcoming  ›",x+tw-105,y+contentTop,105,30,12,accent,true);
  }
  if(i>=5&&i<=6&&r.Ok&&r.UpcomingMedia.Length>0&&mediaW>0&&h>=110&&upcomingBoxes[i].IsEmpty){
   upcomingBoxes[i]=new Rectangle(x,y+top,Math.Min(tw,115),18);
   BTxt(g,"Upcoming  ›",x,y+top,Math.Min(tw,115),18,12,accent,false,true);top+=18;
  }
  int graphH=h-top-3;
  if(graphH>=14)ModernChart(g,i,x,y+top+3,tw,graphH,false);
 }
 void ModernMedia(Graphics g,int i,Result r,int x,int y,int w,int h,Color accent){
  if(h<34)return;
  Round(g,new Rectangle(x,y,w,h),9,C("111a24"));
  int n=Math.Min(3,r.Media.Length);
  bool upcoming=r.UpcomingMedia.Length>0&&w>=105&&h>=56;
  int gap=4,nextW=upcoming?Math.Max(34,n==0?w/2:w/4):0,recentW=w-nextW-(upcoming?gap:0);
  BTxt(g,"RECENT · 72H",x+6,y+2,recentW-10,16,10,accent,false,true);
  if(n==0)BTxt(g,"No imports",x+6,y+19,recentW-12,17,11,dim);int cell=(recentW-8)/Math.Max(1,n);
  int ph=Math.Max(1,Math.Min(114,Math.Min(h-30,(cell-4)*3/2))),pw=Math.Max(1,ph*2/3);
  for(int j=0;j<n;j++){
   int xx=x+4+j*cell;
   PaintPoster(g,r.Media[j],new Rectangle(xx+(cell-pw)/2,y+19,pw,ph),accent);
   if(h>=55)BTxt(g,r.Media[j].Title,xx,y+19+ph,cell-2,13,10,ink);
  }
  if(upcoming){
   int nx=x+recentW+gap;var p=r.UpcomingMedia[0];
   upcomingBoxes[i]=new Rectangle(nx,y,nextW,h);
   Fill(g,C("2b3947"),nx-3,y+5,1,Math.Max(1,h-10));
   BTxt(g,"NEXT",nx+2,y+2,nextW-4,16,10,accent,false,true);
   int nh=Math.Min(ph,Math.Max(1,(nextW-7)*3/2)),nw=Math.Max(1,nh*2/3);
   PaintPoster(g,p,new Rectangle(nx+(nextW-nw)/2,y+19,nw,nh),accent);
   BTxt(g,p.Date.ToString("M/d"),nx+2,y+19+nh,nextW-4,13,10,dim);
  }
 }
 void ModernWeather(Graphics g,Result r,int x,int y,int w,int h){
  CardHeader(g,"Local weather",r.State,Clock(8),x,y,w,tones[8]);
  if(r.Weather.Length==0){BTxt(g,r.Main,x,y+26,w,30,20,ink);BTxt(g,r.Detail,x,y+56,w,20,12,dim);return;}
  int cols=Math.Min(r.Weather.Length,w>=700?4:2),rows=(r.Weather.Length+cols-1)/cols,pitch=Math.Max(25,Math.Min(112,(h-25)/rows)),cell=w/cols;
  for(int j=0;j<Math.Min(4,r.Weather.Length);j++){
   var a=r.Weather[j];int xx=x+j%cols*cell,yy=y+25+j/cols*pitch;
   Round(g,new Rectangle(xx,yy,cell-5,Math.Max(1,pitch-4)),7,C("1b2937"));
   int tempW=Math.Min(66,cell/3);
   BTxt(g,a.City,xx+7,yy+3,cell-tempW-17,20,13,ink,false,true);
   BTxt(g,a.Degree(a.Temp)+"F",xx+cell-tempW-10,yy+2,tempW,22,17,tones[8],true,true);
   if(pitch>=42)BTxt(g,a.Condition+" · H "+a.Degree(a.High)+" / L "+a.Degree(a.Low),xx+7,yy+23,cell-19,16,11,dim);
   if(pitch>=61)BTxt(g,"Rain "+a.Num(a.Rain)+"% · Wind "+a.Num(a.Wind)+" mph",xx+7,yy+40,cell-19,16,11,dim);
   if(pitch>=78)BTxt(g,"Feels "+a.Degree(a.Feels)+" · Humidity "+a.Num(a.Humidity)+"%",xx+7,yy+57,cell-19,16,11,dim);
  }
 }
 void ModernPlex(Graphics g,Result r,int x,int y,int w,int h){
  int n=r.Lines.Length/2;
  int cols=w>=1000&&n>=5?3:w>=590&&n>=2?2:1;
  int total=(n+cols-1)/cols;
  int header=25;
  if(n==0)CardHeader(g,"Plex · 0 active",r.State,Clock(2),x,y,w,gold);
  int recW=90;
  if(w>=360){
   plexRecoveryBox=new Rectangle(x+w-recW-4,y+25,recW,20);
   Round(g,plexRecoveryBox,6,C("293b4c"));
   BTxt(g,"Recovery  ›",plexRecoveryBox.X+5,plexRecoveryBox.Y,recW-10,20,11,gold,true,true);
  }
  BTxt(g,r.Host+"   ·   "+r.Detail,x,y+24,w-(w>=360?recW+10:0),19,12,blue);header+=20;
  if(h>=162&&r.HardwareLine!=""){BTxt(g,r.HardwareLine,x,y+header,w,17,11,dim);header+=18;}
  if(n==0){viewers.Visible=false;viewers.Value=0;BTxt(g,"No active streams",x,y+header,w,24,18,mint,false,true);ModernChart(g,2,x,y+header+27,w,h-header-27,false);return;}
  int reserve=h>=180?30:h>=120?20:10;
  int pitch=h>=150?52:43; if(total<=3&&(h-header-reserve)/Math.Max(1,total)>=43)pitch=Math.Min(pitch,(h-header-reserve)/Math.Max(1,total));
  int visible=Math.Max(1,Math.Min(total,(h-header-reserve)/pitch));
  int first=Math.Min(viewers.Value,Math.Max(0,total-visible));
  if(total>visible){
   viewers.Value=first;viewers.Maximum=total-1;viewers.LargeChange=visible;
   viewers.SetBounds(x+w-13,y+header,13,Math.Max(25,visible*pitch));w-=17;
  }else viewers.Value=0;
  viewers.Visible=total>visible;
  int start=first*cols,end=Math.Min(n,start+visible*cols); CardHeader(g,"Plex · "+n+" active"+(total>visible?" · "+(start+1)+"–"+end+" shown":""),r.State,Clock(2),x,y,w,gold);
  int cell=(w+5)/cols;
  for(int j=start;j<end;j++){
   int ix=x+(j%cols)*cell,iy=y+header+((j-start)/cols)*pitch;
   Round(g,new Rectangle(ix,iy,cell-5,pitch-4),7,C("1c2b39"));
   int posterW=pitch>=50?34:25;
   PaintPoster(g,j<r.Media.Length?r.Media[j]:null,new Rectangle(ix+5,iy+3,posterW,pitch-10),gold);
   int tx=ix+posterW+11,tw=cell-posterW-22;
   var p=j<r.Playback.Length?r.Playback[j]:new Playback();
   string loc=p.Location??"";int locW=tw>=170?48:0;
   BTxt(g,r.Lines[2*j],tx,iy+1,tw-locW,17,13,ink,false,true);
   if(locW>0)BTxt(g,loc,tx+tw-locW,iy+1,locW,17,10,loc=="LAN"?mint:blue,true);
   if(pitch>=50){
    BTxt(g,r.Lines[2*j+1],tx,iy+18,tw,14,11,dim);
    BTxt(g,p.Compact(tw<300),tx,iy+31,tw-34,13,10,blue);
    BTxt(g,p.Percent,tx+tw-34,iy+31,34,13,10,ink,true);
   }else{
    BTxt(g,r.Lines[2*j+1]+" · "+p.Compact(true),tx,iy+18,tw-32,14,10,dim);
    BTxt(g,p.Percent,tx+tw-32,iy+18,32,14,10,ink,true);
   }
   Track(g,tx,iy+pitch-8,tw,3,p.Fraction,gold);
  }
  int top=header+pitch*visible;
  if(h-top>=14)ModernChart(g,2,x,y+top+1,w,h-top-1,false);
 }
 void ModernStorage(Graphics g,int i,int x,int y,int w,int h,Color accent){
  string state=StorageState(i),clock=storageBusy[i]?"Checking":storageDue[i]==DateTime.MinValue?"":Math.Max(0,Math.Ceiling((storageDue[i]-DateTime.UtcNow).TotalSeconds))+"s";
  CardHeader(g,HostLabel(i)+" / STORAGE",state,clock,x,y,w,accent);
  var r=storageData[i];
  if(r==null||r.Stale){BTxt(g,!StorageConfigured(i)?"Add connection":r!=null?"Stale report":storageBusy[i]?"Connecting":"Unavailable",x,y+25,w,31,21,accent,false,true);BTxt(g,!StorageConfigured(i)?"Click to configure this server":r!=null?"Sentinel XML is older than 15 minutes":storageNote[i]??"Waiting for report",x,y+57,w,19,12,dim);return;}
  var vols=r.volumes.Where(v=>v.Valid).OrderBy(v=>v.FreePercent).ToArray();
  var disks=r.disks.OrderBy(d=>d.health??-1).ThenByDescending(d=>d.temperatureF??-100).ToArray();
  var hs=disks.Where(d=>d.health.HasValue).Select(d=>d.health.Value).ToArray();
  var ts=disks.Where(d=>d.temperatureF.HasValue).Select(d=>d.temperatureF.Value).ToArray();
  string health=StorageReading.Num(hs.Length==0?(double?)null:hs.Min(),"%"),temp=StorageReading.Num(ts.Length==0?(double?)null:ts.Max(),"°F");
  BTxt(g,disks.Length+" disks   ·   "+health+" min health   ·   "+temp+" max",x,y+25,w,24,w>=530?17:14,ink,false,true);
  BTxt(g,vols.Length==0?"Capacity unavailable":StorageNumber(vols.Sum(v=>v.freeBytes))+" free of "+StorageNumber(vols.Sum(v=>v.sizeBytes))+(r.LowSpace>0?"   ·   "+r.LowSpace+" low-space warning(s)":""),x,y+49,w,18,12,r.LowSpace>0?C("d99c9d"):dim);
  int top=y+70,available=h-70;
  if(available<18)return;
  bool split=w>=440;int leftW=split?w*55/100:w;
  int pitch=available>=90?21:18,offset=available>=36?17:0;
  int rows=Math.Max(0,(available-offset)/pitch);
  if(rows==0)return;
  if(offset>0){
   BTxt(g,"DISKS "+Math.Min(rows,disks.Length)+"/"+disks.Length+" · HEALTH / PERF / TEMP",x,top,leftW-10,16,10,accent,false,true);
   if(split)BTxt(g,"VOLUMES "+Math.Min(rows,vols.Length)+"/"+vols.Length+" · USED",x+leftW+6,top,w-leftW-6,16,10,accent,false,true);
  }
  for(int j=0;j<Math.Min(rows,disks.Length);j++){
   var d=disks[j];int yy=top+offset+j*pitch;
   Color col=d.health.HasValue&&d.health.Value==100?mint:gold;
   int metric=leftW>=260?137:110;
   int labelW=Math.Max(20,leftW-metric-12);
   BTxt(g,"#"+d.id+" "+d.model,x,yy,labelW,pitch-3,11,ink);
   BTxt(g,StorageReading.Num(d.health,"%")+"  /  "+StorageReading.Num(d.performance,"%")+"  /  "+StorageReading.Num(d.temperatureF,"°F"),x+labelW,yy,metric,pitch-3,11,col,true);
   Track(g,x,yy+pitch-4,labelW,3,d.health.HasValue?d.health.Value/100:double.NaN,col);
  }
  if(split){
   int vx=x+leftW+6,vw=w-leftW-6;
   for(int j=0;j<Math.Min(rows,vols.Length);j++){
    var v=vols[j];int yy=top+offset+j*pitch;double used=1-v.FreePercent/100;
    Color col=v.FreePercent<10?C("d99c9d"):accent;
    BTxt(g,v.name,vx,yy,27,pitch-2,12,ink);
    int valueW=40;int trackW=vw-31-valueW;
    Track(g,vx+28,yy+(pitch-8)/2,trackW,8,used,col);
    BTxt(g,(used*100).ToString("0")+"%",vx+vw-valueW,yy,valueW,pitch-2,11,col,true);
   }
  }
 }
 void ModernChart(Graphics g,int i,int x,int y,int w,int h,bool full){
  var points=plots[i];var checks=history[i];if(w<130||h<13)return;
  int gap=14,bw=(w-gap)/2,lx=x+bw+gap;
  Color accent=tones[i],second=i==2?mint:gold;bool dual=(i>=1&&i<=3)||i==7||i==9;
  int label=full?24:h>=27?14:0,axis=full?20:h>=61?15:0;
  if(label>0){BTxt(g,"Latency · "+latency[i]+" ms",x,y,bw,label,full?13:11,dim);if(dual&&bw>=145){var legends=units[i].Split('/');BTxt(g,legends[0].Trim(),lx,y,bw/2,label,full?13:11,accent);BTxt(g,legends[1].Trim(),lx+bw/2,y,bw/2,label,full?13:11,second,true);}else BTxt(g,units[i],lx,y,bw,label,full?13:11,dim);}
  int gy=y+label,gh=h-label-axis-2;if(gh<6)return;
  if(checks.Count>0){
   int max=Math.Max(1,checks.Max()),count=Math.Min(40,checks.Count);
   for(int j=0;j<count;j++){
    int ch=checks[checks.Count-count+j];int index=40-count+j,value=Math.Max(1,(int)((gh-2)*(double)ch/max));
    int xx=x+index*bw/40,ww=Math.Max(1,(index+1)*bw/40-index*bw/40-2);
    Round(g,new Rectangle(xx,gy+gh-value,ww,value),2,accent);
   }
   if(axis>0){BTxt(g,"Last "+count+" checks",x,gy+gh,bw/2,axis,10,dim);BTxt(g,"Peak "+max+" ms",x+bw/2,gy+gh,bw/2,axis,10,dim,true);}
  }else BTxt(g,"Collecting samples",x,gy,bw,gh,11,dim);
  if(points.Count==0){BTxt(g,"Collecting metrics",lx,gy,bw,gh,11,dim);return;}
  double peak=Math.Max(1,points.SelectMany(p=>dual?new[]{p.A,p.B}:new[]{p.A}).Where(v=>!double.IsNaN(v)&&!double.IsInfinity(v)).DefaultIfEmpty(0).Max());
  if(i==0||i==7||i==9)peak=Math.Max(100,peak);
  DateTime end=points.Last().Time;double span=Math.Max(Period(i)*8,(end-points.First().Time).TotalSeconds);
  for(int tick=0;tick<=2;tick++)Fill(g,C("273544"),lx,gy+(gh-1)*tick/2,bw,1);
  for(int j=0;j<(dual?2:1);j++){
   var series=new List<PointF>();Color c=j==0?accent:second;
   Action flush=()=>{
    if(series.Count==0)return;
    if(series.Count>1){
     if(j==0&&!dual){
      var area=new List<PointF>(series);area.Add(new PointF(series.Last().X,gy+gh-1));area.Add(new PointF(series[0].X,gy+gh-1));
      using(var brush=new SolidBrush(Color.FromArgb(38,c)))g.FillPolygon(brush,area.ToArray());
     }
     using(var pen=new Pen(c,1.8f)){pen.LineJoin=LineJoin.Round;pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;if(j==1)pen.DashStyle=DashStyle.Dash;g.DrawLines(pen,series.ToArray());}
    }else Dot(g,c,(int)series[0].X-2,(int)series[0].Y-2,4);
    series.Clear();
   };
   foreach(var p in points){
    double n=j==0?p.A:p.B;if(double.IsNaN(n)||double.IsInfinity(n)){flush();continue;}
    series.Add(new PointF((float)(lx+bw-2-(bw-4)*(end-p.Time).TotalSeconds/span),(float)(gy+gh-2-(gh-3)*Math.Min(1,Math.Max(0,n/peak)))));
   }
   flush();
  }
  if(axis>0){BTxt(g,end.AddSeconds(-span).ToLocalTime().ToString("HH:mm:ss"),lx,gy+gh,bw/2,axis,10,dim);BTxt(g,end.ToLocalTime().ToString("HH:mm:ss"),lx+bw/2,gy+gh,bw/2,axis,10,dim,true);}
 }
}
