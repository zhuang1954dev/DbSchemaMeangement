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
  '實際資料庫':[['ERP Production · SQL Server','db','SQL Server'],['ERP Development · PostgreSQL','db','PostgreSQL'],['CRM · MySQL','db','MySQL']],
  'YAML 資料夾':[['目前專案 YAML','yaml','D:\\Projects\\ERP\\Schema'],['新專案 YAML（空資料夾）','yaml','D:\\Projects\\New\\Schema（空）',true],['指定其他資料夾...','yaml','']],
  'Git 版本':[['main @ a82f31c','git','2026/12/15'],['main @ 91cd824','git','2026/12/10']]
};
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
  h.textContent=s.info[1]==='db'?'資料庫：'+s.info[2]:s.info[1]==='yaml'?'位置：'+(s.info[2]||'尚未指定'):'Commit 日期：'+s.info[2];
  renderPw(side);
}
function swapSources(){
  const a=srcOf('A'),b=srcOf('B');
  fillType('A',b.type);fillSource('A',b.val);fillType('B',a.type);fillSource('B',a.val);
}
fillType('A','實際資料庫');fillSource('A','ERP Development · PostgreSQL');
fillType('B','YAML 資料夾');fillSource('B','目前專案 YAML');
