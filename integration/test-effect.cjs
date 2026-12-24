const fs=require('fs'),vm=require('vm'),assert=require('assert');
const html=fs.readFileSync(__dirname+'/CodexLCD.template.html','utf8');
const sourcePalette=JSON.parse(fs.readFileSync(__dirname+'/nyan-palette.json','utf8'));
const code=html.match(/<script>([\s\S]*?)<\/script>/)[1],logs=[];
const ctx={fillRect(){},createLinearGradient(){return {addColorStop(){}}}};
const s={document:{getElementById(){return {getContext(){return ctx}}}},window:{requestAnimationFrame(){}},
 console:{log(t){logs.push(t)}},Date,JSON,Math,previewState:'Auto',intensity:55};
vm.createContext(s);vm.runInContext(code,s);
s.onCanvasApiEvent({sender:'other',event:'working'});assert.equal(s.state,'idle');
s.onCanvasApiEvent({sender:'GpuLcdTool',event:'working'});assert.equal(s.state,'working');
assert(logs[0]==='GpuLcdState=working;seq=1');
s.onCanvasApiEvent({sender:'GpuLcdTool',event:'unknown'});assert.equal(s.state,'working');
s.previewState='Waiting';s.poll(Date.now());assert.equal(s.manualState,'waiting');assert(s.manualUntil>Date.now());
s.update();assert(typeof ctx.fillStyle==='string');
assert(!html.includes('XMLHttpRequest'));assert(!html.includes('19347'));
console.log('PASS effect sender/state validation, numbered event acknowledgement, manual preview, and rendering; no loopback requests.');

// Expected RGB triples come from the single-source palette.json (no hardcoded hexes in tests).
const paletteJson=JSON.parse(fs.readFileSync(__dirname+'/palette.json','utf8'));
const hexRgb=h=>[parseInt(h.slice(1,3),16),parseInt(h.slice(3,5),16),parseInt(h.slice(5,7),16)];
const NINE={codex:{working:hexRgb(paletteJson.clients.codex.working),waiting:hexRgb(paletteJson.clients.codex.waiting),done:hexRgb(paletteJson.clients.codex.done)},
 claude:{working:hexRgb(paletteJson.clients.claude.working),waiting:hexRgb(paletteJson.clients.claude.waiting),done:hexRgb(paletteJson.clients.claude.done)},
 dsh:{working:hexRgb(paletteJson.clients.dsh.working),waiting:hexRgb(paletteJson.clients.dsh.waiting),done:hexRgb(paletteJson.clients.dsh.done)},
 antigravity:{working:hexRgb(paletteJson.clients.antigravity.working),waiting:hexRgb(paletteJson.clients.antigravity.waiting),done:hexRgb(paletteJson.clients.antigravity.done)}};
const RHYTHM={working:a=>.75+.25*Math.sin(a*Math.PI/1260),waiting:a=>.35+.65*(.5+.5*Math.sin(a*Math.PI/960)),done:a=>.55+.45*Math.min(1,a/1000)};
const scaled=(rgb,k)=>rgb.map(v=>Math.round(v*k));
// 1.0.8: Done fades in once over 1 s, then holds steady (no blinking) for every brand, keeping its own hue.
for(const [brand,event] of [['codex','done'],['claude','claude@done'],['dsh','dsh@done'],['antigravity','antigravity@done']]){
 let clock=0;const doneFrames=[];
 const doneCtx={fillRect(){doneFrames.push(this.fillStyle)}};
 const box={document:{getElementById(){return {getContext(){return doneCtx}}}},window:{requestAnimationFrame(){}},console:{log(){}},
  Date:{now:()=>clock},Math,previewState:'Auto',intensity:100};
 vm.createContext(box);vm.runInContext(code,box);box.onCanvasApiEvent({sender:'GpuLcdTool',event});
 for(clock=0;clock<=3200;clock+=50)box.update();
 const pixels=doneFrames.map(c=>c.match(/\d+/g).map(Number)),base=NINE[brand].done;
 assert.deepEqual(pixels[0],scaled(base,.55),brand+' Done starts at 55%');
 assert.deepEqual(pixels[20],base,brand+' Done reaches full brightness after 1 s');
 assert(pixels.slice(20).every(c=>c.join()===base.join()),brand+' Done holds steady after the fade (no pulse)');
 assert(pixels.slice(0,21).every((c,i,a)=>i===0||c.every((v,j)=>v>=a[i-1][j])),brand+' Done fade never dims');
 assert(new Set(doneFrames.slice(0,21)).size>=15,brand+' Done fade is visible');
 const g=base.indexOf(Math.max(...base));
 assert(pixels.every(c=>c.every((v,j)=>Math.abs(v/c[g]-base[j]/base[g])<.02)),brand+' Done hue is preserved');
}
console.log('PASS Done steady fade-in for Codex/Claude/DSH: 55% to full in 1 s, then constant, hue preserved.');
// Idle follows the GIF palette timeline; heartbeat events must not restart it.
let idleTime=0;const idlePixels=[];
function idleRendered(){return JSON.stringify(idlePixels.slice(-64));}
const idleCtx={fillRect(x,y,w,h){idlePixels.push([x,y,w,h,this.fillStyle]);},createLinearGradient(){return {addColorStop(){}}}};
const idleSandbox={document:{getElementById(){return {getContext(){return idleCtx}}}},window:{requestAnimationFrame(){}},console:{log(){}},Date:{now:()=>idleTime},Math,previewState:'Auto',intensity:100};
vm.createContext(idleSandbox);vm.runInContext(code,idleSandbox);
idleSandbox.update();const first=idleRendered();
const sampled=[];
for(idleTime=0;idleTime<idleSandbox.idleDuration;idleTime+=idleSandbox.idleDuration/24){idleSandbox.update();sampled.push(idleRendered());}
assert(new Set(sampled).size>1,'Idle must follow changing animation colors');
assert.equal(idleSandbox.idleDuration,sourcePalette.duration_ms,'Loop must match the configured rainbow period');
assert.equal(JSON.stringify(idleSandbox.idlePalette),JSON.stringify(sourcePalette.frames),'Rainbow stops must match extracted tail colors');
idleTime=sourcePalette.duration_ms;idleSandbox.update();assert.equal(idleRendered(),first,'Rainbow loop must wrap seamlessly');
const epoch=idleSandbox.idleEpoch;
idleTime=10000;idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle'});idleSandbox.update();assert.equal(idleSandbox.idleEpoch,epoch,'Idle heartbeat must not restart the palette');
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'working'});idleSandbox.update();idleTime+=100;
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle'});idleSandbox.update();assert.equal(idleSandbox.idleEpoch,idleTime,'Returning from a task restarts the idle palette');
console.log('PASS animated idle palette, SAVI-duration loop, heartbeat stability, and task-return restart.');
// Receiving the event late must still use the LCD command clock.
idleTime=1791356400000+2000;
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle@1791356400000@0'});idleSandbox.update();
assert.equal(idleSandbox.idleEpoch,1791356400000,'Transport delay must not shift the start');
const delayedColors=JSON.stringify(idleSandbox.idleColors(idleTime));
idleTime+=idleSandbox.idleDuration;
assert.equal(JSON.stringify(idleSandbox.idleColors(idleTime)),delayedColors,'Clock-based phase must loop');
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle@1791356400000@250'});idleSandbox.update();
assert.equal(idleSandbox.idleEpoch,1791356399750,'Positive offset advances lighting');
idleSandbox.onCanvasApiEvent({sender:'other',event:'idle@1791356400000@0'});
assert.equal(idleSandbox.idleEpoch,1791356399750,'Untrusted sender cannot change phase');
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle@1791356400000@9999'});
assert.equal(idleSandbox.idleEpoch,1791356399750,'Out-of-range phase correction is rejected');
console.log('PASS shared LCD epoch, delayed delivery, loop phase, offset and sender validation.');
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle%401791356400000%40-150'});
assert.equal(idleSandbox.idleEpoch,1791356400150,'SignalRGB passes URL-escaped event text without decoding');
console.log('PASS SignalRGB URL-escaped event compatibility.');
// A 0.1% speed correction changes ten-minute phase by 600 ms; offset stays independent.
const rateEpoch=1791356400000;
const paletteAt=t=>{t=((t%sourcePalette.duration_ms)+sourcePalette.duration_ms)%sourcePalette.duration_ms;const i=Math.floor(t/900),a=sourcePalette.colors[i],b=sourcePalette.colors[(i+1)%6],u=t/900-i;return a.map((v,j)=>v*(1-u)+b[j]*u);};
const closeColor=(a,b)=>assert(Array.from(a).every((v,i)=>Math.abs(v-b[i])<.001));
idleTime=rateEpoch+600000;
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle@'+rateEpoch+'@-600@99.90'});
assert(Math.abs(idleSandbox.idleRate-.999)<1e-12);
closeColor(idleSandbox.idleColors(idleTime),paletteAt(4800));
const ratePhase=JSON.stringify(idleSandbox.idleColors(idleTime));
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle@'+rateEpoch+'@-600@99.90'});
assert.equal(JSON.stringify(idleSandbox.idleColors(idleTime)),ratePhase,'Heartbeat must preserve corrected phase');
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle@'+rateEpoch+'@-600@100.10'});
closeColor(idleSandbox.idleColors(idleTime),paletteAt(6000));
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle@'+rateEpoch+'@0@110.00'});
assert(Math.abs(idleSandbox.idleRate-1.001)<1e-12,'Invalid speed must be ignored');
idleSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'idle@'+rateEpoch+'@0'});
assert.equal(idleSandbox.idleRate,1,'Legacy messages must retain original speed');
console.log('PASS long-run playback rate, independent offset, heartbeat stability and legacy compatibility.');
// The tail's six colors form a continuous spatial rainbow with a smooth wrap.
assert.equal(sourcePalette.screen_duration_ms,900);
assert.equal(sourcePalette.colors.length,6);
for(const row of sourcePalette.frames){
 idleTime=idleSandbox.idleEpoch+row[0];idlePixels.length=0;idleSandbox.update();
 assert.equal(idlePixels.length,65);
 const stripes=idlePixels.slice(1);
 assert(stripes.every((p,i)=>p[0]===i*5 && p[1]===0 && p[2]===5 && p[3]===200));
 assert(new Set(stripes.map(p=>p[4])).size>50,'Rainbow must cover different device positions');
 assert.equal(stripes[0][4],'rgb('+idleSandbox.idleSaturation(row.slice(1)).map(v=>Math.round(v*.45)).join(',')+')');
}
const before=idleSandbox.idleColors(idleSandbox.idleEpoch+idleSandbox.idleDuration-.01);
const after=idleSandbox.idleColors(idleSandbox.idleEpoch+idleSandbox.idleDuration+.01);
assert(Array.from(before).every((v,i)=>Math.abs(v-after[i])<.01),'Loop seam must not flash');
assert(Array.from(idleSandbox.idleSaturation([100,150,200])).every((v,i)=>Math.abs(v-[85,142.5,200][i])<1e-9));
for(const rgb of [[0,0,0],[255,255,255],[128,128,128],[245,250,249],[255,0,50]])assert.deepEqual(Array.from(idleSandbox.idleSaturation(rgb)),rgb);
console.log('PASS Nyan tail colors, full spatial coverage, smooth interpolation and loop seam.');

// Sleep is latched: task events, manual previews, idle timeout, and reload cannot wake it.
let nightTime=100000;const store={};let nightFrames=[];
const nightCtx={fillRect(){nightFrames.push(this.fillStyle)},createLinearGradient(){return {addColorStop(){}}}};
const nightSandbox={document:{getElementById(){return {getContext(){return nightCtx}}}},window:{requestAnimationFrame(){}},console:{log(){}},Date:{now:()=>nightTime},Math,previewState:'Auto',intensity:100,localStorage:{getItem:k=>store[k],setItem:(k,v)=>store[k]=v}};
vm.createContext(nightSandbox);vm.runInContext(code,nightSandbox);
nightSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'sleep'});
for(const ev of ['working','waiting','done','idle','claude@working','claude@waiting','claude@done','dsh@working','dsh@waiting','dsh@done','antigravity@working','antigravity@waiting','antigravity@done']){
 nightSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:ev});nightSandbox.previewState='Working';nightTime+=60000;
 nightFrames=[];nightSandbox.update();assert.deepEqual(nightFrames,['rgb(0,0,0)']);
}
assert.equal(store.GpuLcdNightMode,'1');
vm.runInContext(code,nightSandbox);nightFrames=[];nightSandbox.update();assert.deepEqual(nightFrames,['rgb(0,0,0)']);
nightSandbox.onCanvasApiEvent({sender:'other',event:'wake'});assert.equal(nightSandbox.blackout,true);
nightSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'wake'});nightSandbox.onCanvasApiEvent({sender:'GpuLcdTool',event:'done'});
nightFrames=[];nightSandbox.update();assert(nightFrames.some(c=>c!=='rgb(0,0,0)'));assert.equal(store.GpuLcdNightMode,'0');
console.log('PASS blackout survives task/preview/timeout/reload and only explicit wake restores light.');

// 1.0.8: one 12-color table and one rhythm for all brands; client changes propagate even when the state is unchanged.
const rhythmTrace={};
for(const [brand,prefix] of [['codex','codex@'],['claude','claude@'],['dsh','dsh%40'],['antigravity','antigravity%40']]){
 let ccTime=10000,ccFrames=[],ccStops=[];
 const ccCtx={fillRect(){ccFrames.push(this.fillStyle)},createLinearGradient(){return {addColorStop(p,c){ccStops.push(c)}}}};
 const cc={document:{getElementById(){return {getContext(){return ccCtx}}}},window:{requestAnimationFrame(){}},console:{log(){}},Date:{now:()=>ccTime},Math,previewState:'Auto',intensity:100};
 vm.createContext(cc);vm.runInContext(code,cc);
 const sendCC=event=>cc.onCanvasApiEvent({sender:'GpuLcdTool',event});
 const baseCC=()=>{ccFrames=[];cc.update();return ccFrames[0].match(/\d+/g).map(Number);};
 const colors=NINE[brand];rhythmTrace[brand]={};
 sendCC(brand==='codex'?'claude@working':'working');sendCC(prefix+'working');
 assert.equal(cc.taskClient,brand);assert.equal(cc.state,'working');
 assert.deepEqual(baseCC(),scaled(colors.working,.75),brand+' working base color');
 assert(ccStops.length && ccStops.every(c=>c.includes(colors.working.join(','))),brand+' working glow uses its own working color');
 const flow=[];for(let i=0;i<=2520;i+=60){ccTime=10000+i;flow.push(baseCC());}
 const wmax=Math.max(...flow.map(c=>Math.max(...c))),wmin=Math.min(...flow.map(c=>Math.max(...c))),top=Math.max(...colors.working);
 assert(wmax>=top-1 && Math.abs(wmin-Math.round(top*.5))<=1,brand+' working flows slowly between 50% and 100%');
 rhythmTrace[brand].working=flow.map(c=>Math.max(...c)/top);
 sendCC('unknown@done');assert.equal(cc.state,'working','unknown source rejected');
 const wStart=ccTime;sendCC(prefix+'waiting');const breathe=[];
 for(let i=0;i<=1920;i+=40){ccTime=wStart+i;breathe.push(baseCC());}
 const btop=Math.max(...colors.waiting),bmax=Math.max(...breathe.map(c=>Math.max(...c))),bmin=Math.min(...breathe.map(c=>Math.max(...c)));
 assert(bmax>=btop-1 && Math.abs(bmin-Math.round(btop*.35))<=1,brand+' waiting breathes between 35% and 100%');
 rhythmTrace[brand].waiting=breathe.map(c=>Math.max(...c)/btop);
 sendCC(prefix+'done');assert.deepEqual(baseCC(),scaled(colors.done,.55));ccTime+=1000;
 assert.deepEqual(baseCC(),colors.done);ccTime+=20000;sendCC(prefix+'done');
 assert.deepEqual(baseCC(),colors.done,brand+' Done heartbeat must not restart fade-in');
 if(brand!=='codex'){sendCC('done');assert.equal(cc.taskClient,'codex');assert.notDeepEqual(baseCC(),colors.done,'bare event returns to Codex');}
}
for(const st of ['working','waiting'])for(const brand of ['claude','dsh','antigravity'])
 assert(rhythmTrace[brand][st].every((v,i)=>Math.abs(v-rhythmTrace.codex[st][i])<.02),brand+' '+st+' rhythm matches Codex');
const twelveList=Object.values(NINE).flatMap(o=>Object.values(o).map(c=>c.join()));
assert.equal(new Set(twelveList).size,12,'twelve distinct colors');
console.log('PASS 12-color table, unified working flow / waiting breath / Done fade rhythm, own-color glow, source switching and stable Done.');

// DSH retains its own source at every state, including same-state client switches.
let dsTime=20000,dsFrames=[],dsStops=[],dsLogs=[];
const dsCtx={fillRect(){dsFrames.push(this.fillStyle)},createLinearGradient(){return {addColorStop(p,c){dsStops.push(c)}}}};
const ds={document:{getElementById(){return {getContext(){return dsCtx}}}},window:{requestAnimationFrame(){}},
 console:{log(t){dsLogs.push(t)}},Date:{now:()=>dsTime},Math,previewState:'Auto',intensity:100};
vm.createContext(ds);vm.runInContext(code,ds);
const sendDS=event=>ds.onCanvasApiEvent({sender:'GpuLcdTool',event});
const baseDS=()=>{dsFrames=[];ds.update();return dsFrames[0].match(/\d+/g).map(Number);};
const dsColors=NINE.dsh;
for(const state of ['working','waiting','done']){
 dsTime+=2000;sendDS('claude@'+state);const other=baseDS();
 dsTime+=1;sendDS('dsh%40'+state);
 assert.equal(ds.state,state);assert.equal(ds.taskClient,'dsh');assert.equal(ds.stateStarted,dsTime);
 const actual=baseDS(); // stateStarted was just reset, so the shared rhythm is at age 0
 assert.deepEqual(actual,scaled(dsColors[state],RHYTHM[state](0)),state+' rendered DSH color');
 assert.notDeepEqual(actual,other,state+' must not retain Claude color');
 assert.match(dsLogs[dsLogs.length-1],new RegExp('GpuLcdState='+state+';seq=\\d+;client=dsh$'));
 const started=ds.stateStarted;dsTime+=20000;const before=baseDS();sendDS('dsh@'+state);
 assert.equal(ds.stateStarted,started,state+' heartbeat preserves animation epoch');
 assert.deepEqual(baseDS(),before,state+' heartbeat does not replay animation');
 sendDS(state);assert.equal(ds.taskClient,'codex');assert.notDeepEqual(baseDS(),before,state+' bare legacy event returns to Codex');
}
assert(dsStops.some(c=>c.includes('77,107,254')),'DSH work glow must be blue');
sendDS('dsh@done');const preserved={state:ds.state,client:ds.taskClient,started:ds.stateStarted,updated:ds.updated,seq:ds.sequence};
for(const invalid of ['DSH@done','ANTIGRAVITY@done','dsh@idle','antigravity@idle','dsh@sleep','dsh@unknown','other@working','dsh@done@extra','%','%ZZ','x'.repeat(101),'',null,42]){
 dsTime+=1;sendDS(invalid);
 assert.deepEqual({state:ds.state,client:ds.taskClient,started:ds.stateStarted,updated:ds.updated,seq:ds.sequence},preserved,'reject '+invalid);
}
for(const malformed of [null,undefined,42,{},'dsh@working'])ds.onCanvasApiEvent(malformed);
ds.onCanvasApiEvent({sender:'other',event:'dsh@working'});assert.equal(ds.taskClient,'dsh');assert.equal(ds.state,'done');
ds.previewState='Working';ds.poll(dsTime);const preview=baseDS();
assert.deepEqual(preview,scaled(NINE.codex.working,RHYTHM.working(0)),'manual preview (no source) uses the Codex colors');
ds.previewState='Auto';ds.poll(dsTime);dsTime+=45001;dsFrames=[];ds.update();assert.equal(ds.state,'idle','lost heartbeat safely returns to idle');
console.log('PASS DSH three rendered colors, encoded source switching, per-client Done/heartbeat stability, malformed input and preview fallback.');

// 1.0.7: the persistent nightMode effect property keeps the lights dark across reloads, even without localStorage.
{
 const meta=html.match(/<meta property="nightMode"[^>]*>/);
 assert(meta && /type="boolean"/.test(meta[0]) && /default="0"/.test(meta[0]),'nightMode boolean property must be declared, default off');
 let time=500000,frames=[],out=[];
 const nctx={fillRect(){frames.push(this.fillStyle)},createLinearGradient(){return {addColorStop(){}}}};
 const make=(extra)=>Object.assign({document:{getElementById(){return {getContext(){return nctx}}}},window:{requestAnimationFrame(){}},
  console:{log(t){out.push(t)}},Date:{now:()=>time},Math,previewState:'Auto',intensity:100},extra);
 // No localStorage at all (QtWebEngine did not persist it): the property alone blacks out the very first frame.
 for(const value of [true,1,'1','true']){
  const box=make({nightMode:value});vm.createContext(box);vm.runInContext(code,box);
  box.onCanvasApiEvent({sender:'GpuLcdTool',event:'dsh@working'});
  frames=[];box.update();assert.deepEqual(frames,['rgb(0,0,0)'],'first frame must be black for nightMode='+value);
 }
 // Reload loop: 20 reloads with tasks, previews and heartbeats in between never produce a lit frame.
 const reload=make({nightMode:true});let lit=0;out=[];
 for(let i=0;i<20;i++){
  vm.createContext(reload);vm.runInContext(code,reload);
  for(const ev of ['working','claude@waiting','dsh@done','idle@1791356400000@0','idle']){
   reload.onCanvasApiEvent({sender:'GpuLcdTool',event:ev});reload.previewState=i%2?'Working':'Auto';
   time+=700;frames=[];reload.update();lit+=frames.filter(c=>c!=='rgb(0,0,0)').length;
  }
 }
 assert.equal(lit,0,'reloads while nightMode=true must never light up');
 const boots=out.filter(t=>/^GpuLcdBoot=\d+;night=1$/.test(t));
 assert.equal(boots.length,20,'each reload prints exactly one boot marker reporting blackout');
 assert.equal(out.filter(t=>t.startsWith('GpuLcdBoot=')).length,20,'boot marker is printed once per load, not per frame');
 // wake still lights immediately (legacy protocol), but a reload keeps following the property until GpuLcd clears it.
 reload.onCanvasApiEvent({sender:'GpuLcdTool',event:'wake'});reload.onCanvasApiEvent({sender:'GpuLcdTool',event:'done'});
 frames=[];reload.update();assert(frames.some(c=>c!=='rgb(0,0,0)'),'explicit wake restores light at once');
 reload.onCanvasApiEvent({sender:'GpuLcdTool',event:'sleep'});frames=[];reload.update();assert.deepEqual(frames,['rgb(0,0,0)'],'sleep still blacks out at once');
 // GpuLcd clears the property: the running effect lights up without a reload, and reloads stay lit.
 reload.onCanvasApiEvent({sender:'GpuLcdTool',event:'wake'});reload.nightMode=false;frames=[];reload.update();
 assert(frames.some(c=>c!=='rgb(0,0,0)'),'nightMode=false keeps the effect lit after wake');
 vm.createContext(reload);vm.runInContext(code,reload);frames=[];reload.update();assert(frames.some(c=>c!=='rgb(0,0,0)'),'reload after night off is lit');
 // Property switched on live (written by GpuLcd while the effect runs) blacks out on the next frame without an event.
 reload.nightMode=true;frames=[];reload.update();assert.deepEqual(frames,['rgb(0,0,0)'],'live property change blacks out');
 reload.nightMode=false;frames=[];reload.update();assert(frames.some(c=>c!=='rgb(0,0,0)'),'live property clear restores light');
 // Property absent or false + legacy localStorage still behaves exactly as before (sleep latched across reload).
 const store={};const legacy=make({localStorage:{getItem:k=>store[k],setItem:(k,v)=>store[k]=v}});
 vm.createContext(legacy);vm.runInContext(code,legacy);legacy.onCanvasApiEvent({sender:'GpuLcdTool',event:'sleep'});
 vm.createContext(legacy);vm.runInContext(code,legacy);frames=[];legacy.update();assert.deepEqual(frames,['rgb(0,0,0)'],'legacy localStorage latch kept');
 legacy.nightMode=false;vm.runInContext(code,legacy);frames=[];legacy.update();assert.deepEqual(frames,['rgb(0,0,0)'],'a false property never wakes a sleep latch by itself');
 // The 2 s sleep heartbeat does not flood the canvas log GpuLcd reads for acknowledgements.
 out=[];for(let i=0;i<10;i++)legacy.onCanvasApiEvent({sender:'GpuLcdTool',event:'sleep'});
 assert.equal(out.length,0,'repeated sleep is silent');
 legacy.onCanvasApiEvent({sender:'other',event:'wake'});assert.equal(legacy.blackout,true,'untrusted wake ignored');
 console.log('PASS persistent nightMode property: black first frame, 20 reloads without a lit frame, boot markers, live switching, legacy sleep/wake unchanged.');
}
