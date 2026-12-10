using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
namespace GpuLcd {
 sealed class SignalReadClient : IDisposable {
  Process process; int nextId;
  readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=1024*1024};
  void Send(object data){process.StandardInput.WriteLine(json.Serialize(data));process.StandardInput.Flush();}
  Dictionary<string,object> Request(string method,object parameters){
   int id=++nextId;Send(new {jsonrpc="2.0",id=id,method=method,@params=parameters});
   var end=DateTime.UtcNow.AddSeconds(3);
   while(DateTime.UtcNow<end){
    var line=process.StandardOutput.ReadLineAsync();
    if(!line.Wait(Math.Max(1,(int)(end-DateTime.UtcNow).TotalMilliseconds)))throw new TimeoutException("SignalRGB MCP 超时");
    if(line.Result==null)throw new IOException("SignalRGB MCP 已退出");
    var result=json.DeserializeObject(line.Result) as Dictionary<string,object>;
    if(result!=null && result.ContainsKey("id") && Convert.ToInt32(result["id"])==id)return result;
   }
   throw new TimeoutException("SignalRGB MCP 超时");
  }
  void Connect(){
   if(process!=null && !process.HasExited)return;
   var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VortxEngine");
   var exe=Directory.GetDirectories(root,"app-*").OrderByDescending(Directory.GetLastWriteTimeUtc)
    .Select(d=>Path.Combine(d,"Signal-x64","SignalRgbMcp.exe")).FirstOrDefault(File.Exists);
   if(exe==null)throw new FileNotFoundException("找不到 SignalRGB MCP");
   process=Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8});
   process.ErrorDataReceived+=(s,e)=>{};process.BeginErrorReadLine();
   Request("initialize",new{protocolVersion="2024-11-05",capabilities=new{},clientInfo=new{name="GpuLcdTool",version="1"}});
   Send(new{jsonrpc="2.0",method="notifications/initialized"});
  }
  public string Read(string name,object arguments){
   try{
    Connect();var response=Request("tools/call",new{name=name,arguments=arguments});
    object value;if(!response.TryGetValue("result",out value))throw new IOException("MCP 返回错误");
    var result=value as Dictionary<string,object>;
    if(result==null || !result.TryGetValue("content",out value))return "";
    var list=value as object[];if(list==null)return "";
    return string.Join("\n",list.Select(x=>x as Dictionary<string,object>).Where(x=>x!=null && x.ContainsKey("text")).Select(x=>Convert.ToString(x["text"])));
   }catch{Dispose();throw;}
  }
  public void Dispose(){var p=process;process=null;if(p!=null){try{if(!p.HasExited)p.Kill();}catch{}try{p.Dispose();}catch{}}}
 }
 partial class MainForm {
  // Compatibility name retained; no HTTP listener is opened.
  SignalReadClient signalBridge;
  string sharedState="idle"; bool signalOn;
  DateTime signalAckTime,lastSignalRead;
  string signalAckState="",signalAckClient="codex",lastCanvasMarker="",lastSignalPreview="Auto";
  string SignalAckText { get { return "SignalRGB：灯效脚本已确认 "+(signalAckState=="idle" ? "" : ClientLabel(signalAckClient)+" / ")+signalAckState; } }
  bool signalReadBusy;
  // Persistent "nightMode" effect property: SignalRGB keeps it across effect reloads, unlike the template's
  // localStorage. Pending until a read confirms the loaded effect carries the wanted value (or has no property).
  bool nightPropPending=true; DateTime nightPropUntil=DateTime.UtcNow.AddMinutes(2);
  long lastEffectBoot; bool nightReloadResend; string lastNightPropLog=""; DateTime lastNightPropWrite; bool lastNightPropValue;
  void MarkNightPropPending(){nightPropPending=true;nightPropUntil=DateTime.UtcNow.AddMinutes(2);}
  void StartSignalBridge(){
   if(nightPropPending && !linkCfg.NightMode && !linkCfg.Signal && DateTime.UtcNow>nightPropUntil)nightPropPending=false;
   // Night mode needs the bridge even with lighting sync off: it writes the property and watches for reloads.
   if(!(linkCfg.Signal || linkCfg.NightMode || nightPropPending) || signalReadBusy || (DateTime.UtcNow-lastSignalRead).TotalSeconds<3)return;
   if(signalBridge==null)signalBridge=new SignalReadClient();
   var reader=signalBridge;signalReadBusy=true;lastSignalRead=DateTime.UtcNow;
   bool wantNight=linkCfg.NightMode;
   // Same value rewritten at most every 30 s, in case the read-back lags or never reflects the write.
   bool mayWrite=wantNight!=lastNightPropValue || (DateTime.UtcNow-lastNightPropWrite).TotalSeconds>=30;
   Task.Run(()=>{
    string status="",settings="",logs="",error="",propResult="";bool? prop=null;
    try{
     status=reader.Read("read_status",new{});
     if(status.Contains("Current effect: CodexLCD,")){
      settings=reader.Read("read_effectsettings",new{});
      logs=reader.Read("debug_canvaslogs",new{limit=12});
      prop=SignalProtocol.NightProperty(settings);
      if(prop.HasValue && prop.Value!=wantNight && mayWrite){
       // Only the template's own nightMode property is written; nothing else about the effect changes.
       try{reader.Read("effect_setproperties",new Dictionary<string,object>{{"nightMode",wantNight}});propResult="OK";}
       catch(Exception ex){propResult="ERR "+ex.Message;}
      }
     }
    }catch(Exception ex){error=ex.Message;}
    try{BeginInvoke(new Action(()=>{
     signalReadBusy=false;
     string propLog=propResult=="" ? "" : "SignalRGB 熄灯属性 nightMode="+(wantNight?"true":"false")+" 写入："+propResult;
     if(propLog!="" && propLog!=lastNightPropLog)Log(propLog);   // 写入失败会每 3 秒重试，同样的结果只记一次
     if(propLog!=""){lastNightPropLog=propLog;lastNightPropWrite=DateTime.UtcNow;lastNightPropValue=wantNight;}
     if(error=="" && status.Contains("Current effect: CodexLCD,") && wantNight==linkCfg.NightMode &&
      (!prop.HasValue || (propResult=="" && prop.Value==wantNight)))nightPropPending=false;
     long boot=SignalProtocol.LatestBoot(logs);
     if(boot>0){
      if(lastEffectBoot>0 && boot>lastEffectBoot){
       if(linkCfg.NightMode){
        Log("熄灯中检测到灯效重新加载（GpuLcdBoot="+boot+"），立即重发 sleep");
        signalApplied="";lastSignalTry=DateTime.MinValue;nightReloadResend=true;
       }else{signalWakePending=true;signalApplied="";}   // 重载后的灯效可能沿用旧熄灯标记：补发一次 wake 和当前状态
       BeginInvoke(new Action(TickLinks));
      }
      if(boot>lastEffectBoot)lastEffectBoot=boot;
     }
     if(!linkCfg.Signal)return;
     if(error!=""){signalStatus.Text="SignalRGB：MCP "+error;return;}
     if(!status.Contains("Current effect: CodexLCD,")){signalStatus.Text="SignalRGB：请选中 CodexLCD 灯效";return;}
     var match=System.Text.RegularExpressions.Regex.Match(settings,@"property: previewState,.*?value: ([A-Za-z]+),");
     if(match.Success && match.Groups[1].Value!=lastSignalPreview){
      lastSignalPreview=match.Groups[1].Value;
      string preview=lastSignalPreview.ToLowerInvariant();
      if(preview=="working" || preview=="waiting" || preview=="done" || preview=="idle"){
       Log("SignalRGB 反向预览："+preview);demoClient="codex";demoState=preview;demoUntil=DateTime.UtcNow.AddSeconds(8);TickLinks();
      }
     }
     string marker,ackState,ackClient;
     if(SignalProtocol.LatestAck(logs,out marker,out ackState,out ackClient)){
      if(marker!=lastCanvasMarker){lastCanvasMarker=marker;signalAckState=ackState;signalAckClient=ackClient;signalAckTime=DateTime.UtcNow;}
      signalStatus.Text=SignalAckText;
     }
    }));}catch{}
   });
  }
 }
}

