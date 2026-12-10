using System;
namespace GpuLcd {
 static class LinkTests {
  static int count;
  static void Equal(string expected,string actual){if(expected!=actual)throw new Exception("Expected "+expected+", got "+actual);count++;}
  static LinkEvent E(string eventName,string session,string turn="1"){return new LinkEvent{hook_event_name=eventName,session_id=session,turn_id=turn};}
  // A failing assertion exits with code 1 instead of an unhandled exception (which can hang on an error dialog).
  static int Main(){
   try{Run();return 0;}catch(Exception ex){Console.WriteLine("FAIL: "+ex.Message);return 1;}
  }
  // DeepSeek Harness: own client name, own state, does not disturb the Codex/Claude cases above.
  static void DeepSeek(){
   var t=new DateTime(2026,10,7);
// DeepSeek Harness reports under its own client name and stays separate from Codex with the same session id.
   var ds=new LinkState();var de=E("UserPromptSubmit","same");de.client="dsh";ds.Apply(de,t);
   Equal("working",ds.Current(t));Equal("dsh",ds.CurrentClient);
   var dsStop=E("Stop","same");dsStop.client="dsh";ds.Apply(dsStop,t.AddSeconds(1));
   Equal("done",ds.Current(t.AddSeconds(1)));
   Equal("done",ds.Current(t.AddSeconds(29)));Equal("idle",ds.Current(t.AddSeconds(31)));
   var dsAsk=E("PermissionRequest","b");dsAsk.client="dsh";ds.Apply(dsAsk,t.AddSeconds(60));
   Equal("waiting",ds.Current(t.AddSeconds(60)));Equal("dsh",ds.CurrentClient);
  }
  static void ThreeClientsAndProtocol(){
   var t=new DateTime(2026,10,7);
   Func<string,string,LinkEvent> ev=(client,name)=>{var e=E(name,"same");e.client=client;return e;};
   // Every source can be the first displayed client and receives the same 15 s hold.
   foreach(var first in new[]{"codex","claude","dsh"}){
    var s=new LinkState();s.Apply(ev(first,"UserPromptSubmit"),t);Equal("working",s.Current(t));Equal(first,s.CurrentClient);
    foreach(var other in new[]{"codex","claude","dsh"})if(other!=first)s.Apply(ev(other,"UserPromptSubmit"),t.AddSeconds(2));
    s.Current(t.AddSeconds(14));Equal(first,s.CurrentClient);
    var latest=first=="dsh"?"claude":"dsh";
    // 1.0.7: working stays on the session that started first; newer activity elsewhere no longer takes over.
    s.Apply(ev(latest,"PostToolUse"),t.AddSeconds(15));s.Current(t.AddSeconds(15));Equal(first,s.CurrentClient);
    s.Apply(ev(first,"PermissionRequest"),t.AddSeconds(16));Equal("waiting",s.Current(t.AddSeconds(16)));Equal(first,s.CurrentClient);
    s.ClearClient(first);Equal("working",s.Current(t.AddSeconds(17)));
   }
   // A DSH off/on sequence discards its old state, without clearing other clients.
   var toggle=new LinkState();toggle.Apply(ev("dsh","UserPromptSubmit"),t);toggle.Apply(ev("codex","UserPromptSubmit"),t);
   toggle.ClearClient("dsh");Equal("working",toggle.Current(t));Equal("codex",toggle.CurrentClient);
   Equal("False",LinkState.ClientEnabled("dsh",true,true,false).ToString());
   if(LinkState.ClientEnabled("dsh",true,true,false))toggle.Apply(ev("dsh","PermissionRequest"),t);
   Equal("working",toggle.Current(t));Equal("True",LinkState.ClientEnabled("dsh",false,false,true).ToString());
   toggle.ClearClient("codex");Equal("idle",toggle.Current(t)); // re-enable alone cannot resurrect old DSH work
   toggle.Apply(ev("dsh","UserPromptSubmit"),t.AddSeconds(1));Equal("working",toggle.Current(t.AddSeconds(1)));Equal("dsh",toggle.CurrentClient);
   toggle.Apply(ev("dsh","Stop"),t.AddSeconds(2));Equal("done",toggle.Current(t.AddSeconds(2)));
   toggle.Apply(ev("dsh","Stop"),t.AddSeconds(25));Equal("idle",toggle.Current(t.AddSeconds(32))); // duplicate Stop does not extend Done
   foreach(var invalid in new[]{"unknown","DSH","Codex","",null}){
    var s=new LinkState();s.Apply(ev(invalid,"UserPromptSubmit"),t);Equal("idle",s.Current(t));
    Equal("False",LinkState.ClientEnabled(invalid,true,true,true).ToString());
    Equal(null,SignalProtocol.TaskEvent("working",invalid));
   }
   var empty=new LinkState();empty.Apply(null,t);empty.Apply(ev("dsh","Unexpected"),t);Equal("idle",empty.Current(t));
   var legacy=E("UserPromptSubmit","legacy");Equal("codex",legacy.client);
   foreach(var client in new[]{"codex","claude","dsh"}){
    Equal("True",LinkState.ClientEnabled(client,true,true,true).ToString());
    foreach(var state in new[]{"working","waiting","done"}){
     string wire=client=="codex"?state:client+"@"+state;
     Equal(wire,SignalProtocol.TaskEvent(state,client));
     Equal(wire,SignalProtocol.Event(state,client,false,false,1791356400000,250,100m));
     Equal("sleep",SignalProtocol.Event(state,client,true,true,0,0,100m));
     Equal("wake",SignalProtocol.Event(state,client,false,true,0,0,100m));
    }
    Equal("idle",SignalProtocol.TaskEvent("idle",client));
   }
   Equal("idle@1791356400000@250@99.90",SignalProtocol.Event("idle","dsh",false,false,1791356400000,250,99.9m));
   Equal("idle@1791356400000@-250@105.00",SignalProtocol.Event("idle","dsh",false,false,1791356400000,-250,110m));
   Equal("idle",SignalProtocol.Event("idle","dsh",false,false,0,0,100m));
   Equal(null,SignalProtocol.TaskEvent("bad","dsh"));
   string marker,stateName,source,firstMarker;
   Equal("True",SignalProtocol.LatestAck("GpuLcdState=done;seq=7",out marker,out stateName,out source).ToString());Equal("codex",source);firstMarker=marker;
   Equal("True",SignalProtocol.LatestAck("GpuLcdState=done;seq=7;client=dsh",out marker,out stateName,out source).ToString());Equal("dsh",source);Equal("done",stateName);Equal("False",(firstMarker==marker).ToString());
   foreach(var client in new[]{"claude","codex","dsh"}){
    Equal("True",SignalProtocol.LatestAck("GpuLcdState=working;seq=1;client="+client,out marker,out stateName,out source).ToString());Equal(client,source);
   }
   Equal("True",SignalProtocol.LatestAck("GpuLcdState=working;seq=2;client=claude\nGpuLcdState=waiting;seq=3;client=dsh",out marker,out stateName,out source).ToString());Equal("dsh",source);Equal("waiting",stateName);
   Equal("False",SignalProtocol.LatestAck("GpuLcdState=done;seq=4;client=unknown",out marker,out stateName,out source).ToString());
   Equal("False",SignalProtocol.LatestAck("GpuLcdState=unknown;seq=4;client=dsh",out marker,out stateName,out source).ToString());
   foreach(var suffix in new[]{";client=", ";client=DSH", ";client=dsh!", ";client=null", "x;client=dsh"})
    Equal("False",SignalProtocol.LatestAck("GpuLcdState=done;seq=4"+suffix,out marker,out stateName,out source).ToString());
   Equal("False",SignalProtocol.LatestAck(null,out marker,out stateName,out source).ToString());
  }
  static LinkEvent DshEvent(string name,string turn,string initial=""){
   return new LinkEvent{client="dsh",session_id="recover",turn_id=turn,hook_event_name=name,state=initial};
  }
  static void AtomicWaitingStart(){
   var t=new DateTime(2026,10,7);
   Equal("",new LinkEvent().state); // Omitted extension preserves legacy start behavior.
   // No two-event working -> waiting sequence: one Apply replaces an old working/closed turn directly.
   foreach(var old in new[]{"working","closed"}){
    var s=new LinkState();s.Apply(DshEvent("UserPromptSubmit","old"),t);
    if(old=="closed")s.Apply(DshEvent("Stop","old"),t.AddSeconds(1));
    s.Apply(DshEvent("UserPromptSubmit","new","waiting"),t.AddSeconds(2));
    Equal("waiting",s.Current(t.AddSeconds(2)));Equal("dsh",s.CurrentClient);Equal("1",s.Snapshot().Length.ToString());
    // A stale old-turn completion/tool event must not close or overwrite the recovered waiting turn.
    foreach(var stale in new[]{"Stop","PostToolUse","PermissionRequest","Interrupt","SessionEnd"}){
     s.Apply(DshEvent(stale,"old","working"),t.AddSeconds(3));Equal("waiting",s.Current(t.AddSeconds(3)));
    }
    s.Apply(DshEvent("UserPromptSubmit","new","waiting"),t.AddSeconds(4));
    Equal("waiting",s.Current(t.AddSeconds(4)));Equal("1",s.Snapshot().Length.ToString());
    s.Apply(DshEvent("Stop","new","waiting"),t.AddSeconds(5));Equal("done",s.Current(t.AddSeconds(5)));
    foreach(var late in new[]{"PermissionRequest","PostToolUse","PreToolUse","Stop"}){
     s.Apply(DshEvent(late,"new","waiting"),t.AddSeconds(20));Equal("done",s.Current(t.AddSeconds(20)));
    }
    Equal("idle",s.Current(t.AddSeconds(35))); // Duplicate Stop does not extend the 30 s done window.
   }
   foreach(var initial in new[]{"",null,"working"}){
    var s=new LinkState();s.Apply(DshEvent("UserPromptSubmit","old"),t);s.Apply(DshEvent("Stop","old"),t);
    s.Apply(DshEvent("UserPromptSubmit","new",initial),t.AddSeconds(1));Equal("working",s.Current(t.AddSeconds(1)));
    s.Apply(DshEvent("Stop","new"),t.AddSeconds(2));Equal("done",s.Current(t.AddSeconds(2)));
   }
   foreach(var invalid in new[]{"done","idle","Waiting","WAITING"," ","unknown"}){
    var empty=new LinkState();empty.Apply(DshEvent("UserPromptSubmit","new",invalid),t);Equal("idle",empty.Current(t));Equal("0",empty.Snapshot().Length.ToString());
    var busy=new LinkState();busy.Apply(DshEvent("UserPromptSubmit","old","waiting"),t);
    busy.Apply(DshEvent("UserPromptSubmit","new",invalid),t.AddSeconds(1));Equal("waiting",busy.Current(t.AddSeconds(1)));
    busy.Apply(DshEvent("Stop","old"),t.AddSeconds(2));Equal("done",busy.Current(t.AddSeconds(2))); // Invalid start did not replace old turn.
   }
   foreach(var client in new[]{"codex","claude"}){
    foreach(var initial in new[]{"waiting","invalid"}){
     var s=new LinkState();var e=DshEvent("UserPromptSubmit","new",initial);e.client=client;s.Apply(e,t);
     Equal("working",s.Current(t));Equal(client,s.CurrentClient);
    }
   }
   // The extension is ignored for ordinary events, even when its value is invalid.
   var ordinary=new LinkState();ordinary.Apply(DshEvent("UserPromptSubmit","new","waiting"),t);
   ordinary.Apply(DshEvent("PostToolUse","new","invalid"),t.AddSeconds(1));Equal("working",ordinary.Current(t.AddSeconds(1)));
   ordinary.Apply(DshEvent("PermissionRequest","new","invalid"),t.AddSeconds(2));Equal("waiting",ordinary.Current(t.AddSeconds(2)));
   // Existing waiting source holds 15 s; repeated DSH starts cannot bypass or reset that clock.
   var h=new LinkState();var cc=E("PermissionRequest","cc");cc.client="claude";h.Apply(cc,t);Equal("waiting",h.Current(t));Equal("claude",h.CurrentClient);
   h.Apply(DshEvent("UserPromptSubmit","new","waiting"),t.AddSeconds(2));Equal("waiting",h.Current(t.AddSeconds(2)));Equal("claude",h.CurrentClient);
   h.Apply(DshEvent("UserPromptSubmit","new","waiting"),t.AddSeconds(10));h.Current(t.AddSeconds(14));Equal("claude",h.CurrentClient);
   h.Current(t.AddSeconds(15));Equal("dsh",h.CurrentClient);
   h.Apply(E("PermissionRequest","cx"),t.AddSeconds(16));h.Current(t.AddSeconds(29));Equal("dsh",h.CurrentClient);
   h.Current(t.AddSeconds(30));Equal("codex",h.CurrentClient);
   // New waiting starts still outrank another client's working state immediately.
   var priority=new LinkState();priority.Apply(E("UserPromptSubmit","cx"),t);priority.Current(t);
   priority.Apply(DshEvent("UserPromptSubmit","new","waiting"),t.AddSeconds(1));Equal("waiting",priority.Current(t.AddSeconds(1)));Equal("dsh",priority.CurrentClient);
  }
  static LinkEvent C(string client,string evt,string session,string turn="1"){var e=E(evt,session,turn);e.client=client;return e;}
  // 1.0.7 display rules: waiting > Done of the last 10 s > the earliest-started working turn > older Done.
  static void PinnedAndDone(){
   var t=new DateTime(2026,10,27);
   // Done is shown ~10 s, then the display returns to the still-working session.
   var d=new LinkState();d.Apply(C("dsh","UserPromptSubmit","a"),t);d.Apply(C("dsh","UserPromptSubmit","b"),t.AddSeconds(1));
   Equal("working",d.Current(t.AddSeconds(2)));Equal("dsh:a",d.CurrentSession);
   d.Apply(C("dsh","Stop","a"),t.AddSeconds(5));Equal("done",d.Current(t.AddSeconds(5)));Equal("dsh:a",d.CurrentSession);
   d.Apply(C("dsh","PostToolUse","b"),t.AddSeconds(9));Equal("done",d.Current(t.AddSeconds(9))); // other work cannot hide it
   Equal("done",d.Current(t.AddSeconds(14.9)));Equal("working",d.Current(t.AddSeconds(15)));Equal("dsh:b",d.CurrentSession);
   d.Apply(C("dsh","Stop","b"),t.AddSeconds(20));Equal("done",d.Current(t.AddSeconds(31))); // nothing works: 30 s fallback
   Equal("done",d.Current(t.AddSeconds(49)));Equal("idle",d.Current(t.AddSeconds(50)));Equal("",d.CurrentSession);
   // A new turn of the same session ends its Done display at once (alone, and beside other work).
   foreach(var client in new[]{"codex","claude","dsh"}){
    var n=new LinkState();n.Apply(C(client,"UserPromptSubmit","s","1"),t);n.Apply(C(client,"Stop","s","1"),t.AddSeconds(3));
    Equal("done",n.Current(t.AddSeconds(3)));
    n.Apply(C(client,"UserPromptSubmit","s",client=="claude"?"":"2"),t.AddSeconds(4));Equal("working",n.Current(t.AddSeconds(4)));Equal(client,n.CurrentClient);
   }
   var nb=new LinkState();nb.Apply(C("claude","UserPromptSubmit","cc",""),t);nb.Apply(C("dsh","UserPromptSubmit","ds"),t.AddSeconds(1));
   nb.Apply(C("dsh","Stop","ds"),t.AddSeconds(2));Equal("done",nb.Current(t.AddSeconds(2)));Equal("dsh",nb.CurrentClient);
   nb.Apply(C("dsh","UserPromptSubmit","ds","2"),t.AddSeconds(3));Equal("working",nb.Current(t.AddSeconds(3)));Equal("claude",nb.CurrentClient);
   // Waiting always preempts: over a fresh Done, over the pinned working session, and over older Done.
   var w=new LinkState();w.Apply(C("codex","UserPromptSubmit","cx"),t);w.Apply(C("claude","UserPromptSubmit","cc",""),t.AddSeconds(1));
   w.Apply(C("codex","Stop","cx"),t.AddSeconds(2));w.Apply(C("dsh","PermissionRequest","ds"),t.AddSeconds(3));
   Equal("waiting",w.Current(t.AddSeconds(3)));Equal("dsh",w.CurrentClient);
   w.Apply(C("dsh","PostToolUse","ds"),t.AddSeconds(4));Equal("done",w.Current(t.AddSeconds(4)));Equal("codex",w.CurrentClient); // back to the 10 s Done
   Equal("working",w.Current(t.AddSeconds(12)));Equal("claude",w.CurrentClient); // cc started before ds
   w.Apply(C("dsh","PermissionRequest","ds"),t.AddSeconds(13));Equal("waiting",w.Current(t.AddSeconds(13)));Equal("dsh",w.CurrentClient);
   w.Apply(C("dsh","PostToolUse","ds"),t.AddSeconds(14));Equal("working",w.Current(t.AddSeconds(14)));Equal("claude",w.CurrentClient); // returns to the pinned one
   // Many sessions: always the earliest start, through two minutes of interleaved tool events.
   var m=new LinkState();string[] order={"codex:x","dsh:y","claude:z"};
   m.Apply(C("codex","UserPromptSubmit","x"),t);m.Apply(C("dsh","UserPromptSubmit","y"),t.AddSeconds(5));m.Apply(C("claude","UserPromptSubmit","z",""),t.AddSeconds(9));
   int flips=0;string last="";
   for(int i=10;i<130;i++){
    var who=order[i%3].Split(':');m.Apply(C(who[0],"PostToolUse",who[1],who[0]=="claude"?"":"1"),t.AddSeconds(i));
    Equal("working",m.Current(t.AddSeconds(i)));if(m.CurrentSession!=last)flips++;last=m.CurrentSession;
   }
   Equal("1",flips.ToString());Equal("codex:x",m.CurrentSession);
   // The pinned turn ends: its Done, then the next-earliest start (dsh:y), not the most recently active (claude:z).
   m.Apply(C("claude","PostToolUse","z",""),t.AddSeconds(130));m.Apply(C("codex","Stop","x"),t.AddSeconds(131));
   Equal("done",m.Current(t.AddSeconds(131)));Equal("codex",m.CurrentClient);
   m.Apply(C("claude","PostToolUse","z",""),t.AddSeconds(140));Equal("working",m.Current(t.AddSeconds(141)));Equal("dsh:y",m.CurrentSession);
   // SessionEnd / Interrupt of the pinned session hands over immediately (no Done for an aborted turn).
   m.Apply(C("dsh","SessionEnd","y"),t.AddSeconds(142));Equal("working",m.Current(t.AddSeconds(142)));Equal("claude:z",m.CurrentSession);
   m.Apply(C("codex","UserPromptSubmit","x","2"),t.AddSeconds(143));m.Apply(C("claude","Interrupt","z",""),t.AddSeconds(144));
   Equal("working",m.Current(t.AddSeconds(144)));Equal("codex:x",m.CurrentSession);
   // A silent pinned session expires after 30 minutes and the next one takes over.
   var x=new LinkState();x.Apply(C("codex","UserPromptSubmit","old"),t);x.Apply(C("dsh","UserPromptSubmit","new"),t.AddSeconds(1));
   for(int min=1;min<=31;min++)x.Apply(C("dsh","PostToolUse","new"),t.AddMinutes(min));
   Equal("working",x.Current(t.AddMinutes(29)));Equal("codex:old",x.CurrentSession);
   Equal("working",x.Current(t.AddMinutes(31)));Equal("dsh:new",x.CurrentSession);
   // Claude sends empty turn ids: its start time is the UserPromptSubmit moment, a new prompt restarts it.
   var c=new LinkState();c.Apply(C("claude","UserPromptSubmit","cc",""),t);c.Apply(C("codex","UserPromptSubmit","cx"),t.AddSeconds(1));
   c.Apply(C("claude","PostToolUse","cc",""),t.AddSeconds(30));Equal("working",c.Current(t.AddSeconds(30)));Equal("claude",c.CurrentClient);
   c.Apply(C("claude","UserPromptSubmit","cc",""),t.AddSeconds(40));Equal("working",c.Current(t.AddSeconds(40)));Equal("codex",c.CurrentClient);
   // Claude Done keeps its 120 s fallback once the 10 s display is over and nothing works.
   c.Apply(C("codex","Stop","cx"),t.AddSeconds(41));c.Apply(C("claude","Stop","cc",""),t.AddSeconds(42));
   Equal("done",c.Current(t.AddSeconds(42)));Equal("claude",c.CurrentClient); // newest Done first
   Equal("done",c.Current(t.AddSeconds(100)));Equal("claude",c.CurrentClient);Equal("idle",c.Current(t.AddSeconds(162)));
   // Mixed three clients end to end, including waiting while the pinned one works.
   var mix=new LinkState();
   mix.Apply(C("dsh","UserPromptSubmit","d"),t);mix.Apply(C("claude","UserPromptSubmit","c",""),t.AddSeconds(2));mix.Apply(C("codex","UserPromptSubmit","x"),t.AddSeconds(4));
   Equal("working",mix.Current(t.AddSeconds(5)));Equal("dsh",mix.CurrentClient);
   mix.Apply(C("codex","PermissionRequest","x"),t.AddSeconds(6));Equal("waiting",mix.Current(t.AddSeconds(6)));Equal("codex",mix.CurrentClient);
   mix.Apply(C("codex","PostToolUse","x"),t.AddSeconds(7));Equal("working",mix.Current(t.AddSeconds(7)));Equal("dsh",mix.CurrentClient);
   mix.Apply(C("claude","Stop","c",""),t.AddSeconds(8));Equal("done",mix.Current(t.AddSeconds(8)));Equal("claude",mix.CurrentClient);
   Equal("working",mix.Current(t.AddSeconds(18)));Equal("dsh",mix.CurrentClient);
   mix.Apply(C("dsh","Stop","d"),t.AddSeconds(20));Equal("done",mix.Current(t.AddSeconds(20)));Equal("dsh",mix.CurrentClient);
   Equal("working",mix.Current(t.AddSeconds(30)));Equal("codex",mix.CurrentClient);
   mix.Apply(C("codex","Stop","x"),t.AddSeconds(31));Equal("done",mix.Current(t.AddSeconds(31)));Equal("codex",mix.CurrentClient);
   Equal("done",mix.Current(t.AddSeconds(60)));Equal("codex",mix.CurrentClient);
   Equal("done",mix.Current(t.AddSeconds(61)));Equal("claude",mix.CurrentClient); // Codex 30 s over, Claude keeps its 120 s
   Equal("done",mix.Current(t.AddSeconds(127)));Equal("idle",mix.Current(t.AddSeconds(128)));
   // Same-instant starts resolve deterministically, independent of insertion order.
   var a1=new LinkState();a1.Apply(C("dsh","UserPromptSubmit","q"),t);a1.Apply(C("claude","UserPromptSubmit","q",""),t);
   var a2=new LinkState();a2.Apply(C("claude","UserPromptSubmit","q",""),t);a2.Apply(C("dsh","UserPromptSubmit","q"),t);
   a1.Current(t);a2.Current(t);Equal(a1.CurrentSession,a2.CurrentSession);
  }
  // GPU LCD restore/re-send rules, driven tick by tick like MainForm.TickLinks and the revert timer.
  static void ScreenRestore(){
   const string def="img2.savi";
   Equal("dswork.savi",ScreenLink.Movie("working","dsh"));Equal("ccask.savi",ScreenLink.Movie("waiting","claude"));
   Equal("cxdone.savi",ScreenLink.Movie("done","codex"));Equal(null,ScreenLink.Movie("idle","dsh"));
   Equal("True",ScreenLink.NeedsApply("working","dsh","idle","codex","",def).ToString());      // state change
   Equal("True",ScreenLink.NeedsApply("working","dsh","working","claude","ccwork.savi",def).ToString()); // client change
   Equal("False",ScreenLink.NeedsApply("working","dsh","working","dsh","dswork.savi",def).ToString());
   Equal("True",ScreenLink.NeedsApply("working","dsh","working","dsh",def,def).ToString());   // restored behind the link's back
   Equal("False",ScreenLink.NeedsApply("working","dsh","working","dsh","other.savi",def).ToString()); // explicit external play stays
   Equal("False",ScreenLink.NeedsApply("idle","dsh","idle","dsh",def,def).ToString());
   Equal("False",ScreenLink.NeedsApply("idle","dsh","idle","codex","other.savi",def).ToString());
   Equal("False",ScreenLink.NeedsApply("working","dsh","working","dsh",def,"").ToString());
   Equal("False",ScreenLink.RevertToDefault("working").ToString());Equal("False",ScreenLink.RevertToDefault("waiting").ToString());
   Equal("False",ScreenLink.RevertToDefault("done").ToString());Equal("True",ScreenLink.RevertToDefault("idle").ToString());
   // Simulate 2 h of 1 s ticks: an external timed restore fires every 7 min and a stray "revert" lands every 11 min.
   int resends;
   Equal("0",ScreenDrift(true,out resends).ToString());if(resends==0)throw new Exception("stray revert was never exercised");count++;
   // Negative control: the 1.0.6 rules (no re-send, unconditional timed restore) leave the screen out of step.
   if(ScreenDrift(false,out resends)==0)throw new Exception("negative control did not reproduce the 1.0.6 drift");count++;
  }
  static int ScreenDrift(bool fixedRules,out int resends){
   const string def="img2.savi";
   var t=new DateTime(2026,10,27);var s=new LinkState();
   string applied="idle",appliedClient="codex",playing=def;int wrong=0;resends=0;
   for(int sec=0;sec<7200;sec++){
    var now=t.AddSeconds(sec);
    if(sec%600==0)s.Apply(C("dsh","UserPromptSubmit","a",sec.ToString()),now);
    if(sec%600==300)s.Apply(C("dsh","Stop","a",(sec-300).ToString()),now);
    if(sec%900==0)s.Apply(C("claude","UserPromptSubmit","b",""),now);
    if(sec%900==700)s.Apply(C("claude","Stop","b",""),now);
    if(sec%420==419){ // revert timer fires
     if(!fixedRules || ScreenLink.RevertToDefault(s.Current(now)))playing=def; else applied="restore";
    }
    if(sec%660==659)playing=def; // e.g. a manual pipe "revert"; the next tick must take the screen back
    string state=s.Current(now),client=s.CurrentClient;
    bool apply=fixedRules ? ScreenLink.NeedsApply(state,client,applied,appliedClient,playing,def)
     : state!=applied || client!=appliedClient && state!="idle";
    if(apply){
     if(state!="idle" && state==applied && client==appliedClient)resends++;
     playing=state=="idle"?def:ScreenLink.Movie(state,client);applied=state;appliedClient=client;
    }
    if(playing!=(state=="idle"?def:ScreenLink.Movie(state,client)))wrong++;
   }
   return wrong;
  }
  static void NightParsing(){
   string settings="default: Auto,label: Preview / LCD test,order: 0,property: previewState,type: combobox,value: Auto,values: Auto|Working|Waiting|Done|Idle,\n"+
    "default: 55,label: 亮度,live: true,max: 100,min: 5,order: 0,property: intensity,step: 1,type: number,value: 100,";
   Equal("",Convert.ToString(SignalProtocol.NightProperty(settings))); // old template: no property
   foreach(var v in new[]{"true","1","True"})Equal("True",Convert.ToString(SignalProtocol.NightProperty(settings+"\ndefault: 0,label: Night blackout (set by GpuLcd),order: 0,property: nightMode,type: boolean,value: "+v+",")));
   foreach(var v in new[]{"false","0"})Equal("False",Convert.ToString(SignalProtocol.NightProperty("default: 0,label: Night,property: nightMode,type: boolean,value: "+v+",\n"+settings)));
   Equal("",Convert.ToString(SignalProtocol.NightProperty("property: nightMode,type: boolean,value: maybe,")));
   Equal("",Convert.ToString(SignalProtocol.NightProperty("property: nightModeX,value: true,")));
   Equal("",Convert.ToString(SignalProtocol.NightProperty(null)));
   Equal("0",SignalProtocol.LatestBoot("CodexLCD>: GpuLcdState=working;seq=3;client=dsh [51:14]").ToString());
   Equal("1793768599999",SignalProtocol.LatestBoot("CodexLCD>: GpuLcdBoot=1793768599999;night=1 [72:2]\nCodexLCD>: GpuLcdBlackout=on;ts=1\nCodexLCD>: GpuLcdBoot=1793768500000;night=0 [72:2]").ToString());
   Equal("0",SignalProtocol.LatestBoot(null).ToString());
  }
  static void Antigravity(){
   var t=new DateTime(2026,12,9);
   Equal("UserPromptSubmit",LinkState.AntigravityEventName("PreInvocation",0,"",false,""));
   Equal("PostToolUse",LinkState.AntigravityEventName("PreInvocation",2,"",false,""));
   Equal("PermissionRequest",LinkState.AntigravityEventName("PreToolUse",0,"ask_question",false,""));
   Equal("PermissionRequest",LinkState.AntigravityEventName("PreToolUse",0,"notify_user",false,""));
   Equal("PermissionRequest",LinkState.AntigravityEventName("PreToolUse",0,"request_user_input",false,""));
   Equal("PermissionRequest",LinkState.AntigravityEventName("PreToolUse",0,"write_file",true,""));
   Equal("PermissionRequest",LinkState.AntigravityEventName("PreToolUse",0,"edit_file",true,""));
   Equal("",LinkState.AntigravityEventName("PreToolUse",0,"write_file",false,""));
   Equal("",LinkState.AntigravityEventName("PreToolUse",0,"read_file",false,""));
   Equal("PostToolUse",LinkState.AntigravityEventName("PostToolUse",1,"ask_question",false,""));
   Equal("Stop",LinkState.AntigravityEventName("Stop",1,"",false,"NO_TOOL_CALL"));
   Equal("Interrupt",LinkState.AntigravityEventName("Stop",1,"",false,"USER_CANCELED"));
   Equal("",LinkState.AntigravityEventName("SessionStart",0,"",false,""));
   Equal("True",LinkState.KnownClient("antigravity").ToString());
   Equal("codex",LinkState.ResolveDemoClient(null));
   Equal("codex",LinkState.ResolveDemoClient(""));
   Equal("codex",LinkState.ResolveDemoClient("codex"));
   Equal("claude",LinkState.ResolveDemoClient("claude"));
   Equal("dsh",LinkState.ResolveDemoClient("dsh"));
   Equal("antigravity",LinkState.ResolveDemoClient("antigravity"));
   Equal(null,LinkState.ResolveDemoClient("Antigravity"));
   Equal(null,LinkState.ResolveDemoClient("unknown"));
   Equal("False",LinkState.ClientEnabled("antigravity",true,true,true,false).ToString());
   Equal("True",LinkState.ClientEnabled("antigravity",false,false,false,true).ToString());
   Equal("agwork.savi",ScreenLink.Movie("working","antigravity"));
   Equal("agask.savi",ScreenLink.Movie("waiting","antigravity"));
   Equal("agdone.savi",ScreenLink.Movie("done","antigravity"));
   Equal(null,ScreenLink.Movie("idle","antigravity"));
   var ag=new LinkState();
   ag.Apply(new LinkEvent{client="antigravity",session_id="conv-1",hook_event_name="UserPromptSubmit"},t);
   Equal("working",ag.Current(t));Equal("antigravity",ag.CurrentClient);
   ag.Apply(new LinkEvent{client="antigravity",session_id="conv-1",hook_event_name="PermissionRequest"},t.AddSeconds(1));
   Equal("waiting",ag.Current(t.AddSeconds(1)));Equal("antigravity",ag.CurrentClient);
   ag.Apply(new LinkEvent{client="antigravity",session_id="conv-1",hook_event_name="PostToolUse"},t.AddSeconds(2));
   Equal("working",ag.Current(t.AddSeconds(2)));
   ag.Apply(new LinkEvent{client="antigravity",session_id="conv-1",hook_event_name="Stop"},t.AddSeconds(3));
   Equal("done",ag.Current(t.AddSeconds(20)));Equal("idle",ag.Current(t.AddSeconds(34)));
   ag.Apply(new LinkEvent{client="antigravity",session_id="conv-2",hook_event_name="UserPromptSubmit"},t.AddSeconds(40));
   ag.Apply(new LinkEvent{client="antigravity",session_id="conv-2",hook_event_name="Interrupt"},t.AddSeconds(41));
   Equal("idle",ag.Current(t.AddSeconds(41)));
   foreach(var st in new[]{"working","waiting","done"}){
    Equal("antigravity@"+st,SignalProtocol.TaskEvent(st,"antigravity"));
    string marker,sn,src;
    Equal("True",SignalProtocol.LatestAck("GpuLcdState="+st+";seq=9;client=antigravity",out marker,out sn,out src).ToString());
    Equal("antigravity",src);Equal(st,sn);
   }
  }
  static void Run(){
   var s=new LinkState();var t=new DateTime(2026,10,7);
   Equal("idle",s.Current(t));
   s.Apply(E("UserPromptSubmit","a"),t);Equal("working",s.Current(t));
   s.Apply(E("PermissionRequest","a"),t);Equal("waiting",s.Current(t));
   s.Apply(E("UserPromptSubmit","b"),t);Equal("waiting",s.Current(t));
   s.Apply(E("PostToolUse","a"),t);Equal("working",s.Current(t));
   // 1.0.7: a just-finished turn is shown for 10 s even while B still works.
   s.Apply(E("Stop","a"),t);Equal("done",s.Current(t));
   s.Apply(E("PreToolUse","a"),t);Equal("done",s.Current(t)); // Closed A must not resurrect (it would read working).
   s.Apply(E("Stop","b"),t);Equal("done",s.Current(t));
   Equal("done",s.Current(t.AddSeconds(29)));Equal("idle",s.Current(t.AddSeconds(30)));
   s.Apply(E("UserPromptSubmit","a","2"),t.AddSeconds(40));
   s.Apply(E("Stop","a","1"),t.AddSeconds(41));Equal("working",s.Current(t.AddSeconds(41)));
   s.Apply(E("PermissionRequest","a","2"),t.AddSeconds(42));Equal("waiting",s.Current(t.AddSeconds(42)));
   s.Apply(E("Interrupt","a","2"),t.AddSeconds(43));Equal("idle",s.Current(t.AddSeconds(43)));
   s.Apply(E("UserPromptSubmit","c"),t);Equal("idle",s.Current(t.AddMinutes(31)));
   s.Apply(E("UserPromptSubmit","d"),t);s.Apply(E("SessionEnd","d"),t);Equal("idle",s.Current(t));
   DeepSeek();
   ThreeClientsAndProtocol();
   AtomicWaitingStart();
   // Claude's notifications: prompts wait for the user, the idle reminder ends the turn, others are ignored.
   Equal("PermissionRequest",LinkState.ClaudeEventName("Notification",""));
   Equal("PermissionRequest",LinkState.ClaudeEventName("Notification","permission_prompt"));
   Equal("PermissionRequest",LinkState.ClaudeEventName("Notification","elicitation_dialog"));
   Equal("Stop",LinkState.ClaudeEventName("Notification","idle_prompt"));
   Equal("Notification",LinkState.ClaudeEventName("Notification","auth_success"));
   Equal("PostToolUse",LinkState.ClaudeEventName("PostToolUse","idle_prompt"));
   // A lost Stop: the idle reminder a minute later closes the turn instead of showing "waiting" for 30 minutes.
   var lost=new LinkState();
   var lw=E("UserPromptSubmit","lost","");lw.client="claude";lost.Apply(lw,t);
   var reminder=E(LinkState.ClaudeEventName("Notification","idle_prompt"),"lost","");reminder.client="claude";lost.Apply(reminder,t.AddSeconds(60));
   Equal("done",lost.Current(t.AddSeconds(60)));Equal("idle",lost.Current(t.AddSeconds(200)));
   s.Clear();
   var ce=E("UserPromptSubmit","same");ce.client="claude";s.Apply(ce,t);
   s.Apply(E("UserPromptSubmit","same"),t.AddSeconds(1));
   Equal("working",s.Current(t.AddSeconds(1)));Equal("claude",s.CurrentClient); // 1.0.7: the earliest start is shown
   var cw=E("PermissionRequest","same");cw.client="claude";s.Apply(cw,t.AddSeconds(2));
   Equal("waiting",s.Current(t.AddSeconds(2)));Equal("claude",s.CurrentClient);
   s.ClearClient("claude");Equal("working",s.Current(t.AddSeconds(3)));
   s.Clear();
   var cd=E("Stop","c");cd.client="claude";s.Apply(cd,t);
   Equal("done",s.Current(t.AddSeconds(119)));Equal("idle",s.Current(t.AddSeconds(121)));
   // Two clients working at once: the shown client holds for 15 s instead of flipping on every tool event.
   Func<string,string,string,LinkEvent> CE=(evt,session,client)=>{var e=E(evt,session);e.client=client;return e;};
   var h=new LinkState();
   h.Apply(CE("UserPromptSubmit","cc","claude"),t);Equal("working",h.Current(t));Equal("claude",h.CurrentClient);
   h.Apply(CE("UserPromptSubmit","cx","codex"),t.AddSeconds(2));Equal("working",h.Current(t.AddSeconds(2)));Equal("claude",h.CurrentClient);
   h.Apply(CE("PostToolUse","cc","claude"),t.AddSeconds(3));h.Apply(CE("PostToolUse","cx","codex"),t.AddSeconds(5));
   h.Current(t.AddSeconds(5));Equal("claude",h.CurrentClient);
   h.Current(t.AddSeconds(14));Equal("claude",h.CurrentClient);
   h.Current(t.AddSeconds(16));Equal("claude",h.CurrentClient); // 1.0.7: no 15 s flip, the earliest start stays
   h.Apply(CE("PostToolUse","cc","claude"),t.AddSeconds(17));h.Current(t.AddSeconds(17));Equal("claude",h.CurrentClient);
   // A more urgent state is never held back.
   h.Apply(CE("PermissionRequest","cc","claude"),t.AddSeconds(18));Equal("waiting",h.Current(t.AddSeconds(18)));Equal("claude",h.CurrentClient);
   // The pinned turn ending shows its Done for 10 s, then the next working session.
   h.Apply(CE("PostToolUse","cc","claude"),t.AddSeconds(19));h.Current(t.AddSeconds(19));Equal("claude",h.CurrentClient);
   h.Apply(CE("Stop","cc","claude"),t.AddSeconds(20));Equal("done",h.Current(t.AddSeconds(20)));Equal("claude",h.CurrentClient);
   Equal("done",h.Current(t.AddSeconds(29)));Equal("working",h.Current(t.AddSeconds(30)));Equal("codex",h.CurrentClient);
   PinnedAndDone();
   ScreenRestore();
   NightParsing();
   Antigravity();
   Console.WriteLine(count+" state-machine assertions passed.");
  }
 }
}
