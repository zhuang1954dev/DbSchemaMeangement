/* 比對第一步：選基準與目標（schema-compare.md） */
/* ---------- stepper ---------- */
const STEPS={c:['選基準與目標','檢視差異並勾選','收集清單與執行']};
const cur={c:1},reached={c:1};
function setStep(k,n){
  cur[k]=n;reached[k]=Math.max(reached[k],n);
  if(k==='c'){document.getElementById('compare').classList.toggle('wide',n===2);if(n!==2)closeDetailWin();}
  STEPS[k].forEach((_,i)=>document.getElementById(k+(i+1)).classList.toggle('active',i+1===n));
  const box=document.getElementById(k+'Stepper');
  box.innerHTML=STEPS[k].map((s,i)=>{
    const idx=i+1,cls=idx===n?'current':idx<=reached[k]?'done':'';
    return (i?'<div class="step-line"></div>':'')+
      `<div class="step ${cls}" ${cls==='done'?`onclick="setStep('${k}',${idx})"`:''}><span class="n">${idx<n||(cls==='done'&&idx!==n)?'✓':idx}</span>${s}</div>`;
  }).join('');
}
/* ---------- 來源 ---------- */
const SRC={
  '實際資料庫':[['ERP Production · SQL Server','db','SQL Server'],['ERP Development · PostgreSQL','db','PostgreSQL'],['CRM · MySQL','db','MySQL'],['手動輸入...','manual','']],
  'YAML 資料夾':[['目前專案 YAML','yaml','D:\\Projects\\ERP\\Schema'],['指定其他資料夾...','other','']]
};
/* 手動輸入的連線欄位與其他資料夾的路徑欄 */
const MANUAL_FORM=`<label>資料庫類型</label><select><option>SQL Server</option><option>MySQL / MariaDB</option><option>PostgreSQL</option><option>Oracle</option></select>
<div style="display:grid;grid-template-columns:1fr 100px;gap:10px"><div><label>Server</label><input type="text" placeholder="localhost"></div><div><label>Port</label><input type="text" placeholder="預設"></div></div>
<label>Database</label><input type="text"><label>Login</label><input type="text">
<label style="display:flex;align-items:center;gap:7px;color:var(--text)"><input type="checkbox">信任伺服器憑證</label>
<div class="hint">臨時連線不會存進任何專案，關閉工具後就清除。</div>`;
const OTHER_FORM=`<label>YAML 資料夾</label><div style="display:flex;gap:8px"><input type="text" placeholder="資料夾路徑"><button class="btn" style="white-space:nowrap">瀏覽…</button></div>`;
function fillType(side,type){
  const t=document.getElementById('type'+side);
  t.innerHTML=Object.keys(SRC).map(x=>`<option ${x===type?'selected':''}>${x}</option>`).join('');
  fillSource(side);
}
function fillSource(side,value){
  const type=document.getElementById('type'+side).value,v=document.getElementById('value'+side);
  v.innerHTML=SRC[type].map(o=>`<option ${o[0]===value?'selected':''}>${o[0]}</option>`).join('');
  hintSource(side);
}
function srcOf(side){
  const type=document.getElementById('type'+side).value,val=document.getElementById('value'+side).value;
  return {type,val,info:SRC[type].find(o=>o[0]===val)};
}
function hintSource(side){
  const s=srcOf(side),h=document.getElementById('hint'+side);
  h.textContent=s.info[1]==='db'?'資料庫：'+s.info[2]:s.info[1]==='yaml'?'位置：'+s.info[2]:'';
  h.style.display=h.textContent?'':'none';
  document.getElementById('form'+side).innerHTML=s.info[1]==='manual'?MANUAL_FORM:s.info[1]==='other'?OTHER_FORM:'';
  renderPw(side);
}
function swapSources(){
  const a=srcOf('A'),b=srcOf('B');
  fillType('A',b.type);fillSource('A',b.val);fillType('B',a.type);fillSource('B',a.val);
}
fillType('A','實際資料庫');fillSource('A','ERP Development · PostgreSQL');
fillType('B','YAML 資料夾');fillSource('B','目前專案 YAML');
