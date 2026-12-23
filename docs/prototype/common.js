/* 共用：側邊欄、頂部列、頁尾、提示訊息、確認視窗、密碼視窗 */
const PAGES={home:['首頁','home.html'],compare:['比對並更新','compare.html'],browser:['專案 Schema','browse.html'],connections:['資料庫連線','connections.html'],settings:['專案設定','project-settings.html']};
function go(id){location.href=PAGES[id][1];}
// 文字大小：拖曳滑桿，或按 − ＋ 每次 1%；只改變字體大小，最大 100%，縮小不設下限（到 10% 為止，0% 會看不到文字）
let zoom=Math.min(100,Math.max(10,+localStorage.getItem('dsm.zoom')||100));
// 只放大文字：版面寬度、間距不變
function applyZoom(){localStorage.setItem('dsm.zoom',zoom);document.documentElement.style.setProperty('--fs',zoom/100);const v=document.getElementById('zoomVal');if(v)v.textContent=zoom+'%';const r=document.getElementById('zoomRange');if(r)r.value=zoom;}
function zoomBy(step){zoom=step===0?100:Math.min(100,Math.max(10,zoom+step));applyZoom();}
document.addEventListener('keydown',e=>{if(!e.ctrlKey)return;if(e.key==='+'||e.key==='='){e.preventDefault();zoomBy(1);}else if(e.key==='-'){e.preventDefault();zoomBy(-1);}else if(e.key==='0'){e.preventDefault();zoomBy(0);}});
// home.html#noproject 示範剛開啟工具、還沒選擇專案的狀態
const noProject=()=>location.hash==='#noproject';
function renderShell(){
  const page=document.body.dataset.page,nav=(id,icon)=>`<div title="${PAGES[id][0]}" class="nav ${id===page?'active':''}" data-page="${id}" onclick="go('${id}')"><span class="nav-icon">${icon}</span><span class="label">${PAGES[id][0]}</span></div>`;
  document.getElementById('sidebar').innerHTML=`
  <div class="brand"><div class="brand-icon">⌘</div><span class="label">DbSchemaManager</span></div>
  <div class="pc-mini nav" title="ERP 系統專案（點選切換專案）" id="pcMini" onclick="switchProject()"><span class="nav-icon">▰</span></div>
  <div class="project-card">
    <strong id="pcName">▰ ERP 系統專案</strong>
    <p id="pcDir">D:\\Projects\\ERP\\Schema</p>
    <button class="btn" style="width:100%" onclick="switchProject()">切換專案 ⌄</button>
  </div>
  ${nav('home','⌂')}
  <div class="nav-title">PROJECT</div>
  ${nav('browser','▤')}${nav('connections','◉')}${nav('settings','⚙')}
  <div class="nav collapse-btn" onclick="toggleSidebar()" title="收合／展開側邊欄"><span class="nav-icon" id="sbIcon">«</span><span class="label">收合側邊欄</span></div>`;
  document.getElementById('topbar').innerHTML=`<span class="crumb" id="crumbProject" onclick="go('home')">ERP 系統專案</span><span class="muted">/</span><strong id="crumb">${PAGES[page][0]}</strong>`;
  document.getElementById('footer').innerHTML='<span>DbSchemaManager</span><span class="zoom" title="文字大小：拖曳調整，最大 100%">文字大小<button class="btn btn-sm" onclick="zoomBy(-1)">−</button><input type="range" id="zoomRange" min="10" max="100" step="1" value="100" oninput="zoom=+this.value;applyZoom()"><button class="btn btn-sm" onclick="zoomBy(1)">+</button><span id="zoomVal">100%</span></span>';
  applyZoom();
  document.body.insertAdjacentHTML('beforeend',`
<div class="modal-bg" id="cfBg">
  <div class="modal" style="width:min(400px,90vw)">
    <h3 id="cfTitle"></h3><div id="cfMsg" style="font-size:calc(13px*var(--fs));line-height:1.7"></div>
    <div class="modal-actions"><button class="btn" onclick="closeConfirm(false)">取消</button><button class="btn btn-danger" id="cfOk" onclick="closeConfirm(true)"></button></div>
  </div>
</div>
<div class="modal-bg" id="pwBg">
  <div class="modal" style="width:min(380px,90vw)">
    <h3 id="pwTitle"></h3><div class="hint" style="margin-top:0">密碼不會儲存，工具開著期間記住。</div>
    <div class="field"><input type="password" id="pwIn"></div>
    <div class="modal-actions"><button class="btn" onclick="closePw(false)">取消</button><button class="btn btn-primary" onclick="closePw(true)">連線</button></div>
  </div>
</div>
<div id="toast"></div>`);
}
function renderProject(){
  const none=noProject(),name=none?'尚未選擇專案':'ERP 系統專案';
  document.getElementById('pcName').textContent='▰ '+name;document.getElementById('pcDir').style.display=none?'none':'';document.getElementById('pcName').style.cssText=none?'display:block;margin-bottom:8px':'';
  document.getElementById('pcMini').title=name+'（點選切換專案）';document.getElementById('crumbProject').textContent=name;
}
function switchProject(){
  if(noProject()){history.replaceState(null,'',location.pathname);renderProject();toast('已切換到 ERP 系統專案');}else toast('切換專案');
}
// 多行輸入框：預設 3 行（rows），隨內容增高；視窗到達畫面高度後改在框內捲動
function autoGrow(t){
  t.style.height='';const rest=t.closest('.modal').offsetHeight-t.offsetHeight,border=t.offsetHeight-t.clientHeight;
  t.style.height=Math.min(Math.max(t.offsetHeight,t.scrollHeight+border),innerHeight-rest)+'px';
}
let toastTimer;
function toast(msg){const t=document.getElementById('toast');t.textContent=msg;t.classList.add('show');clearTimeout(toastTimer);toastTimer=setTimeout(()=>t.classList.remove('show'),1800);}
const esc=t=>t.replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;');
let confirmCb=null;
function askConfirm(title,msg,go,cb){confirmCb=cb;document.getElementById('cfTitle').textContent=title;document.getElementById('cfMsg').textContent=msg;
  document.getElementById('cfOk').textContent=go;document.getElementById('cfBg').classList.add('show');}
function closeConfirm(ok){document.getElementById('cfBg').classList.remove('show');if(ok&&confirmCb)confirmCb();confirmCb=null;}
function toggleSidebar(){
  const c=document.querySelector('.app').classList.toggle('sb-collapsed');
  document.getElementById('sbIcon').textContent=c?'»':'«';localStorage.setItem('dsm.sb',c?'1':'0');
}
/* 密碼：不存檔，第一次連線時輸入，工具開著期間記住（跨頁面以 sessionStorage 保存） */
const PW=(()=>{const k='dsm.pw',get=()=>JSON.parse(sessionStorage.getItem(k)||'[]'),put=a=>sessionStorage.setItem(k,JSON.stringify(a));
  const fk='dsm.pwFailed',failed=()=>JSON.parse(sessionStorage.getItem(fk)||'{}'),setFailed=(n,v)=>{const f=failed();if(v)f[n]=v;else delete f[n];sessionStorage.setItem(fk,JSON.stringify(f));};
  const drop=n=>put(get().filter(x=>x!==n));
  return {has:n=>get().includes(n),add:n=>{setFailed(n);const a=get();if(!a.includes(n))put([...a,n]);},delete:n=>{drop(n);setFailed(n);},
    fail:(n,v)=>{drop(n);setFailed(n,v);},last:n=>failed()[n]||''};})();
/* 展示連線失敗：密碼輸入 wrong。失敗後密碼欄保留輸入的內容 */
const BAD_PW='wrong';
function badPw(conn,id){
  if(PW.has(conn)||document.getElementById(id+'In')?.value!==BAD_PW)return false;
  PW.fail(conn,BAD_PW);return true;
}
let pwCb=null,pwConn='';
function askPw(conn,cb){pwConn=conn;pwCb=cb;document.getElementById('pwTitle').textContent=conn+' 的密碼';document.getElementById('pwIn').value=PW.last(conn);document.getElementById('pwBg').classList.add('show');}
function closePw(ok){if(ok){const v=document.getElementById('pwIn').value;if(!v){toast('請輸入密碼');return;}
    if(v===BAD_PW){PW.fail(pwConn,v);document.getElementById('pwBg').classList.remove('show');pwCb=null;toast('連線失敗：密碼錯誤');return;}PW.add(pwConn);}
  document.getElementById('pwBg').classList.remove('show');if(ok&&pwCb)pwCb();pwCb=null;}
const connName=v=>v.split(' · ')[0];
const isDbSrc=s=>s.info[1]==='db'||s.info[1]==='manual';
const srcConn=s=>s.info[1]==='manual'?'臨時連線':connName(s.val);
function pwField(conn,id){
  if(PW.has(conn))return `<div class="hint saved">✓ 已輸入 ${conn} 的密碼（工具開著期間記住）　<a href="#" onclick="PW.delete('${conn}');${id.startsWith('pw')?`renderPw('${id.slice(-1)}')`:'actChanged()'};return false" style="color:var(--accent)">重新輸入</a></div>`;
  return `<label>${conn} 的密碼</label><input type="password" id="${id}In" value="${esc(PW.last(conn)).replace(/"/g,'&quot;')}" placeholder="第一次連線需要輸入" ${id==='actPw'?'oninput="checkConfirm()"':''}>`;
}
function renderPw(side){
  const s=srcOf(side),el=document.getElementById('pw'+side);if(!el)return;
  el.innerHTML=isDbSrc(s)?pwField(srcConn(s),'pw'+side):'';
}
function takePw(conn,id){
  if(PW.has(conn))return true;
  const v=document.getElementById(id+'In')?.value;if(!v)return false;PW.add(conn);return true;
}
const loadStore=()=>{try{return JSON.parse(localStorage.getItem('dsm.saved')||'[]');}catch(e){return [];}};
const putStore=v=>localStorage.setItem('dsm.saved',JSON.stringify(v));
renderShell();renderProject();window.addEventListener('hashchange',renderProject);
if(localStorage.getItem('dsm.sb')==='1'){document.querySelector('.app').classList.add('sb-collapsed');document.getElementById('sbIcon').textContent='»';}
