using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class Lab {
 readonly Rectangle[] railBoxes=new Rectangle[7];
 int railHover=-1;
 void ToggleFullScreen(){
  bool full=FormBorderStyle==FormBorderStyle.None;
  WindowState=FormWindowState.Normal;
  FormBorderStyle=full?FormBorderStyle.Sizable:FormBorderStyle.None;
  if(!full)WindowState=FormWindowState.Maximized;
 }
 bool RailClick(Point pt){
  int hit=Array.FindIndex(railBoxes,b=>b.Contains(pt));
  switch(hit){
   case 0:Options();break;
   case 1:RefreshAll();break;
   case 2:ToggleFullScreen();break;
   case 3:PlexRecovery();break;
   case 4:StorageDetails(2);break;
   case 5:StorageDetails(7);break;
   case 6:if(String.IsNullOrEmpty(cfg[8].Url))WeatherSetup();else Details(8);break;
   default:return false;
  }
  return true;
 }
 static void FrameElbow(Graphics g,int x,int y,int rail,int pad,Color tint){
  // Custom curved housing joins the horizontal header to the control column.
  int bend=x+rail,tip=pad+118;
  using(var path=new GraphicsPath()){
   path.StartFigure();
   path.AddBezier(x,y+35,x,y+12,x+15,y,x+37,y);
   path.AddLine(x+37,y,tip,y);
   path.AddLine(tip,y,tip,y+13);
   path.AddLine(tip,y+13,bend+24,y+13);
   path.AddBezier(bend+24,y+13,bend+8,y+13,bend,y+24,bend,y+39);
   path.AddLine(bend,y+39,bend,y+62);
   path.AddLine(bend,y+62,x,y+62);
   path.AddLine(x,y+62,x,y+35);
   path.CloseFigure();
   using(var b=new SolidBrush(tint))g.FillPath(b,path);
  }
 }
 static void RailLabel(Graphics g,Rectangle rect,string a,string b,bool compact,Color fore){
  int size=compact?10:13;
  if(b=="")BTxt(g,a,rect.X+5,rect.Bottom-28,rect.Width-11,22,size,fore,true,true);
  else{
   int yy=rect.Bottom-37;
   BTxt(g,a,rect.X+5,yy,rect.Width-11,15,size,fore,true,true);
   BTxt(g,b,rect.X+5,yy+15,rect.Width-11,15,size,fore,true,true);
  }
 }
 void PaintFrame(Graphics g,int w,int h,int rail,int pad,int margin,int head,int foot){
  Color lavender=C("a591c8"),peach=C("d0a17c"),ice=C("88a2c5"),aqua=C("86b5ab"),rose=C("c08d9b"),sand=C("d2b78d"),charcoal=C("171c28");
  FrameElbow(g,margin,12,rail,pad,ice);
  int start=pad+124,end=w-margin,remaining=end-start;
  if(remaining>25){
   int segA=(remaining-14)*60/100,segB=(remaining-14)*24/100,segC=remaining-14-segA-segB;
   Round(g,new Rectangle(start,12,segA,13),4,lavender);
   Round(g,new Rectangle(start+segA+7,12,segB,13),4,peach);
   Round(g,new Rectangle(start+segA+segB+14,12,segC,13),6,aqua);
  }
  // Keep each rail block an actual touch-friendly shortcut, not a decorative number.
  var palette=new[]{ice,C("829ab9"),C("a3a5cf"),peach,aqua,lavender,sand};
  string[] primary={"PANELS","REFRESH","FULL","PLEX","PRIMARY","SECONDARY","WEATHER"};
  string[] secondary={"SETTINGS","","SCREEN","RECOVERY","STORAGE","STORAGE",""};
  if(rail<70){primary[0]="PANELS";secondary[0]="";primary[1]="POLL";primary[3]="PLEX";secondary[3]="CTRL";secondary[4]="DISK";primary[5]="SEC";secondary[5]="DISK";primary[6]="WX";}
  int available=h-head-foot,buttonGap=5;
  int bh=Math.Max(32,Math.Min(125,(available-6*buttonGap-20)/7));
  int y=head;
  for(int i=0;i<railBoxes.Length;i++){
   if(i==3)y+=7;
   Rectangle r=new Rectangle(margin,y,rail,bh);railBoxes[i]=r;
   Color c=palette[i];if(railHover==i)c=ControlPaint.Light(c,.2f);
   Round(g,r,7,c);
   if(rail>=70)Fill(g,Color.FromArgb(50,charcoal),r.X+4,r.Y+7,3,Math.Max(1,r.Height-14));
   RailLabel(g,r,primary[i],secondary[i],rail<70,charcoal);
   y+=bh+buttonGap;
  }
  int rest=h-foot-y;
  if(rest>12){
   // Slim tail echoes the rounded frame without stealing content space.
   Round(g,new Rectangle(margin,y,rail,Math.Max(1,rest)),9,C("4a5b79"));
   if(rest>=50){
    Round(g,new Rectangle(margin+9,y+10,rail-18,4),2,C("879bbe"));
    Round(g,new Rectangle(margin+9,y+21,rail-18,4),2,C("879bbe"));
   }
  }
  Round(g,new Rectangle(margin,h-foot+8,rail,11),5,rose);
 }
}
