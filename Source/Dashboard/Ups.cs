using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using System.Globalization;
using D=System.Collections.Generic.Dictionary<string,object>;
partial class Probe {
 static string UpsNum(double n,string unit){return double.IsNaN(n)?"--":n.ToString("0.#",CultureInfo.InvariantCulture)+unit;}
 static double UpsValue(D d,string k,double min,double max){double n=N(d,k);return n>=min&&n<=max?n:double.NaN;}
 static bool UpsTrue(D d,string k){return d.ContainsKey(k)&&d[k] is bool&&(bool)d[k];}
 internal static Result UpsStats(string raw){
  var d=Parse(raw);
  if(Opt(d,"schema")!="homelabcommunity-ups-v1")throw new FormatException("Unexpected UPS schema");
  string status=Opt(d,"status");
  if(!UpsTrue(d,"available"))return new Result("REVIEW","UPS readings unavailable",status){Lines=new[]{"PowerPanel Personal: "+status,"Keep its Current Status window available. No readings are invented."}};
  string source=Opt(d,"source");double charge=UpsValue(d,"charge",0,100),runtime=UpsValue(d,"runtime",0,100000),volts=UpsValue(d,"volts",1,500),load=UpsValue(d,"loadPercent",0,200),watts=UpsValue(d,"watts",0,100000);
  bool utility=source.Equals("AC Utility",StringComparison.OrdinalIgnoreCase)||source.Equals("AC Utility Power",StringComparison.OrdinalIgnoreCase);
  bool battery=source.IndexOf("battery",StringComparison.OrdinalIgnoreCase)>=0;
  bool normal=status.IndexOf("working normally",StringComparison.OrdinalIgnoreCase)>=0;
  string state=battery?"ON BATTERY":utility&&normal?"ONLINE":"REVIEW";
  string main=(utility?"AC utility":battery?"On battery":source)+"    /    "+UpsNum(charge,"%")+" charge";
  string detail="Runtime "+UpsNum(runtime," min")+"   /   Load "+UpsNum(watts," W")+"   /   "+UpsNum(volts," V");
  string next=Opt(d,"batteryStatus")+"   /   Load "+UpsNum(load,"%");
  return new Result(state,main,detail){Ok=true,A=charge,B=load,Next=next,Lines=new[]{"Source: "+source,"Battery charge: "+UpsNum(charge,"%"),"Estimated runtime: "+UpsNum(runtime," min"),"Output voltage: "+UpsNum(volts," V"),"Load: "+UpsNum(load,"%")+" / "+UpsNum(watts," W"),"Battery: "+Opt(d,"batteryStatus"),"Input power: "+Opt(d,"inputCondition"),"Output power: "+Opt(d,"outputCondition"),"Hardware: "+Opt(d,"hardwareStatus"),"Battery health: "+Opt(d,"batteryHealth"),"PowerPanel status: "+status,"Read at: "+Opt(d,"readAt"),"Source: PowerPanel Personal accessibility interface (read-only)."}};
 }
 static async Task<Result> Ups(HttpClient h,Station s){
  if(!h.BaseAddress.Scheme.Equals("https",StringComparison.OrdinalIgnoreCase))return new Result("REVIEW","HTTPS required","Use the UPS collector HTTPS address");
  if(String.IsNullOrWhiteSpace(s.Key))return new Result("AUTH","UPS key required","Enter the read-only collector key");
  h.DefaultRequestHeaders.Add("X-Api-Key",s.Key.Trim());
  return UpsStats(await Read(h,"metrics"));
 }
 internal static Result UpsTests(){
  string sample="{\"schema\":\"homelabcommunity-ups-v1\",\"available\":true,\"source\":\"AC Utility Power\",\"charge\":100,\"runtime\":25,\"volts\":119,\"loadPercent\":31,\"watts\":279,\"batteryStatus\":\"Fully Charged\",\"status\":\"The UPS is working normally.\",\"batteryHealth\":\"Locked\"}";
  var a=UpsStats(sample);if(!a.Ok||a.State!="ONLINE"||a.A!=100||a.B!=31||!a.Detail.Contains("279 W")||!a.Detail.Contains("119 V"))throw new Exception("UPS parser");
  if(UpsStats(sample.Replace("AC Utility Power","Battery Power")).State!="ON BATTERY")throw new Exception("UPS battery alert");
  var b=UpsStats("{\"schema\":\"homelabcommunity-ups-v1\",\"available\":false,\"status\":\"Window unavailable\"}");
  if(b.Ok||b.State!="REVIEW")throw new Exception("UPS missing data");
  return a;
 }
}
partial class Lab {
 void UpsTransition(string previous,Result r){
  if(r.State=="ON BATTERY"&&previous!="ON BATTERY"||r.State=="ONLINE"&&previous=="ON BATTERY"){
   bool battery=r.State=="ON BATTERY";
   string msg=battery?"UPS switched to battery power":"UPS utility power restored";
   events.Insert(0,DateTime.Now.ToString("MMM dd HH:mm:ss")+"   "+msg);
   if(events.Count>100)events.RemoveAt(100);
   if(popup)tray.ShowBalloonTip(5000,"Home Lab Community",msg,battery?System.Windows.Forms.ToolTipIcon.Warning:System.Windows.Forms.ToolTipIcon.Info);
   if(sound&&battery)System.Media.SystemSounds.Exclamation.Play();
  }
 }
}
