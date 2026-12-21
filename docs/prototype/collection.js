/* 比對第三步：收集清單、暫存、警告、SQL 預覽視窗（collection.md） */
let savedSig=null,savedAt='';
const isDirty=()=>savedSig!==JSON.stringify(order)||(document.getElementById('listName')?.value.trim()||savedName)!==savedName;
let curSaved=null,savedName='';
const stamp=()=>{const t=new Date(),z=n=>String(n).padStart(2,'0');return `${t.getFullYear()}/${z(t.getMonth()+1)}/${z(t.getDate())} ${z(t.getHours())}:${z(t.getMinutes())}`;};
function saveList(){
  const name=document.getElementById('listName').value.trim()||(srcOf('A').val+' → '+srcOf('B').val);
  const list=loadStore(),now=stamp();
  const rec={id:curSaved||Date.now(),name,savedAt:now,a:srcOf('A'),b:srcOf('B'),order:[...order]};
  const i=list.findIndex(x=>x.id===rec.id);i<0?list.unshift(rec):(list[i]=rec);putStore(list);
  curSaved=rec.id;savedName=name;savedSig=JSON.stringify(order);savedAt=now.slice(11);
  document.getElementById('listName').value=name;
  renderOutput();toast('已暫存「'+name+'」（'+order.length+' 項）');
}
function loadSaved(id){
  const x=loadStore().find(v=>v.id===id);if(!x)return;
  fillType('A',x.a.type);fillSource('A',x.a.val);fillType('B',x.b.type);fillSource('B',x.b.val);
  useDataset();DIFF.forEach(d=>d.on=x.order.includes(d.id));order=[...x.order];
  curSaved=x.id;savedName=x.name;savedSig=JSON.stringify(order);savedAt=x.savedAt.slice(11);
  reached.c=3;runCompare(true);toSql();
  document.getElementById('listName').value=x.name;renderOutput();
  toast('已載入「'+x.name+'」');
}
/* ---------- SQL ---------- */
function toSql(){
  document.getElementById('resultPanel').style.display='none';
  setStep('c',3);renderOutput();
}
function renderOutput(){
  const sel=selected();
  document.getElementById('orderBody').innerHTML=sel.map((d,i)=>`<tr draggable="true" data-id="${d.id}">
    <td class="handle">⠿</td><td>${i+1}</td><td><span class="pill ${KIND_CLS[d.rk]}">${d.rk}</span></td><td>${d.obj}</td><td>${d.name}<div class="muted" style="font-size:calc(11px*var(--fs));margin-top:3px">${d.item}</div></td>
    <td><button class="icon-btn" ${i?'':'disabled'} onclick="move(${d.id},-1)" title="上移">↑</button>
        <button class="icon-btn" ${i<sel.length-1?'':'disabled'} onclick="move(${d.id},1)" title="下移">↓</button>
        <button class="icon-btn" onclick="removeItem(${d.id})" title="移出">✕</button></td></tr>`).join('')
    ||'<tr><td colspan="6" class="muted">沒有收集的項目，請回到差異勾選</td></tr>';
  bindDrag();
  document.getElementById('colCount').textContent=sel.length;
  const groups=warnGroups(sel);
  document.getElementById('warnBody').innerHTML=warnHtml(groups);
  document.getElementById('warnPanel').style.display=groups.length?'':'none';
  document.getElementById('warnCount').textContent=groups.length+' 個物件';
  const dirty=isDirty(),st=document.getElementById('saveState');
  st.innerHTML=savedSig===null?'<span class="dirty">● 尚未暫存</span>':dirty?'<span class="dirty">● 已變更，尚未暫存</span>':`<span class="saved">✓ 已暫存 ${savedAt}</span>`;
  document.getElementById('saveBtn').disabled=!sel.length||!dirty;
  document.getElementById('needSave').style.display=dirty?'':'none';
  document.querySelectorAll('.action.act').forEach(b=>b.disabled=dirty||!sel.length);
  document.getElementById('previewBtn').disabled=!sel.length;
}
// 警告：只看收集清單中的項目，同一個物件一個區塊，依清單順序列出原因
function reasonsOf(d){
  const sub=d.item.startsWith('（')?'':d.item+'：',rs=[];
  if(d.precision)rs.push({t:sub+'時間精度可能改變',red:false});
  if(d.kind==='刪除')rs.push({t:sub+'包含 DROP 語句',red:true});
  if(d.noTx)rs.push({t:sub+'不能在交易中執行，無法「執行更新」到 SQL Server / PostgreSQL，請移出清單後改用「產生 SQL 檔案」',red:true});
  return rs;
}
function warnGroups(sel){
  const groups=[];
  sel.forEach(d=>{
    const rs=reasonsOf(d);if(!rs.length)return;
    let g=groups.find(x=>x.name===d.name);
    if(!g)groups.push(g={name:d.name,rs:[]});
    g.rs.push(...rs);
  });
  return groups;
}
const warnHtml=groups=>groups.map(g=>`<div class="notice${g.rs.some(r=>r.red)?' red':''}"><strong>${g.name}</strong>`+
  g.rs.map(r=>`<div style="margin-top:4px">・${r.t}</div>`).join('')+'</div>').join('');
// SQL 預覽視窗：全部一起顯示，或依清單順序一個檔案一個（檔名同「產生 SQL 檔案」的一個項目一個檔案）
let pvMode='all',pvIdx=0;
const sqlLabel=d=>'-- '+d.name+(d.item.startsWith('（')?'':'.'+d.item)+'\n'+d.sql;
function openPreview(){
  pvMode='all';pvIdx=0;document.querySelector('input[name="pvMode"]').checked=true;
  document.getElementById('pvDesc').textContent=`依清單順序產生 ${selected().length} 段 SQL（${srcOf('B').val}）。`;
  renderPreview();document.getElementById('pvBg').classList.add('show');
}
function renderPreview(){
  const sel=selected(),each=pvMode==='each',files=document.getElementById('pvFiles');
  files.style.display=each?'':'none';
  // 有警告的檔案在檔名前標示 ⚠（紅色原因為紅色）
  files.innerHTML=sel.map((d,i)=>{const rs=reasonsOf(d),w=rs.length?`<span style="color:var(--${rs.some(r=>r.red)?'red':'yellow'})">⚠ </span>`:'';
    return `<div class="pv-file ${i===pvIdx?'sel':''}" onclick="pvIdx=${i};renderPreview()">${w}${String(i+1).padStart(3,'0')}_${slug(d)}.sql</div>`;}).join('');
  // 警告：全部一起顯示時列出清單的所有警告；一個檔案一個時只列出這個檔案的警告
  document.getElementById('pvWarn').innerHTML=warnHtml(warnGroups(each?[sel[pvIdx]]:sel));
  document.getElementById('pvText').textContent=each?sel[pvIdx].sql:sel.map(sqlLabel).join('\n\n');
}
function move(id,dir){const i=order.indexOf(id),j=i+dir;[order[i],order[j]]=[order[j],order[i]];renderOutput();}
function removeItem(id){setOn(id,false);renderOutput();}
let dragId=null;
function bindDrag(){
  document.querySelectorAll('#orderBody tr[draggable]').forEach(tr=>{
    tr.ondragstart=()=>{dragId=+tr.dataset.id;tr.classList.add('dragging');};
    tr.ondragend=()=>tr.classList.remove('dragging');
    tr.ondragover=e=>{e.preventDefault();tr.classList.add('over');};
    tr.ondragleave=()=>tr.classList.remove('over');
    tr.ondrop=e=>{e.preventDefault();const to=+tr.dataset.id;if(dragId===to)return;
      order=order.filter(x=>x!==dragId);order.splice(order.indexOf(to),0,dragId);renderOutput();};
  });
}
