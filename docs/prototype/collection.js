/* 比對第三步：收集清單、暫存、警告、SQL 預覽、未收集的項目（collection.md） */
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
  const skip=DIFF.filter(blocked);
  document.getElementById('skipPanel').style.display=skip.length?'':'none';
  document.getElementById('skipBody').innerHTML=skip.map(d=>`<tr><td>${d.obj}</td><td>${d.name}</td><td><span class="pill ${d.status==='manual'?'manual':'delete'}">${d.status==='manual'?'需手動處理':'不支援'}</span> ${d.reason}</td></tr>`).join('');
  document.getElementById('resultPanel').style.display='none';
  setStep('c',3);renderOutput();
}
function renderOutput(){
  const sel=selected();
  document.getElementById('orderBody').innerHTML=sel.map((d,i)=>`<tr draggable="true" data-id="${d.id}">
    <td class="handle">⠿</td><td>${i+1}</td><td><span class="pill ${KIND_CLS[d.rk]}">${d.rk}</span></td><td>${d.obj}</td><td>${d.name}<div class="muted" style="font-size:11px;margin-top:3px">${d.item}</div></td>
    <td><button class="icon-btn" ${i?'':'disabled'} onclick="move(${d.id},-1)" title="上移">↑</button>
        <button class="icon-btn" ${i<sel.length-1?'':'disabled'} onclick="move(${d.id},1)" title="下移">↓</button>
        <button class="icon-btn" onclick="removeItem(${d.id})" title="移出">✕</button></td></tr>`).join('')
    ||'<tr><td colspan="6" class="muted">沒有收集的項目，請回到差異勾選</td></tr>';
  bindDrag();
  document.getElementById('colCount').textContent=sel.length;
  document.getElementById('sqlText').textContent=sel.map(d=>'-- '+d.name+(d.item.startsWith('（')?'':'.'+d.item)+'\n'+d.sql).join('\n\n');
  const notes=[];
  if(sel.some(d=>d.precision))notes.push('<div class="notice">注意：時間精度可能改變。請確認基準與目標資料庫的時間型別精度。</div>');
  if(sel.some(d=>d.kind==='刪除'))notes.push('<div class="notice red">包含 DROP 語句：'+sel.filter(d=>d.kind==='刪除').map(d=>d.name).join('、')+'。</div>');
  const ntx=sel.filter(d=>d.noTx);
  if(ntx.length)notes.push('<div class="notice red">以下項目不能在交易中執行，清單含有這些項目時無法「執行更新」到 SQL Server / PostgreSQL，請移出清單後改用「產生 SQL 檔案」手動執行：'+ntx.map(d=>d.name+'.'+d.item).join('、')+'。</div>');
  const manual=DIFF.filter(d=>d.status==='manual');
  const uns=DIFF.filter(d=>d.status==='unsupported');
  if(uns.length)notes.push('<div class="notice">有 '+uns.length+' 個刪除 table 或 column 的差異未收集（不支援 DROP TABLE / TRUNCATE TABLE / DROP COLUMN）：'+uns.map(d=>d.name).join('、')+'。</div>');
  if(manual.length)notes.push('<div class="notice">有 '+manual.length+' 個需手動處理的項目未收集：'+manual.map(d=>d.name+'.'+d.item).join('、')+'。</div>');
  document.getElementById('warnBody').innerHTML=notes.join('');
  document.getElementById('warnPanel').style.display=notes.length?'':'none';
  document.getElementById('warnCount').textContent=notes.length+' 則';
  const dirty=isDirty(),st=document.getElementById('saveState');
  st.innerHTML=savedSig===null?'<span class="dirty">● 尚未暫存</span>':dirty?'<span class="dirty">● 已變更，尚未暫存</span>':`<span class="saved">✓ 已暫存 ${savedAt}</span>`;
  document.getElementById('saveBtn').disabled=!sel.length||!dirty;
  document.getElementById('needSave').style.display=dirty?'':'none';
  document.querySelectorAll('.action.act').forEach(b=>b.disabled=dirty||!sel.length);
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
