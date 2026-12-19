/* 首頁：任務入口與暫存的收集清單（collection.md） */
function renderSaved(){
  const list=loadStore();
  document.getElementById('savedBody').innerHTML=list.map(x=>`<tr><td><strong style="font-weight:550">${esc(x.name)}</strong></td>
    <td class="muted">${esc(x.a.val)} → ${esc(x.b.val)}</td><td>${x.order.length}</td><td class="muted">${x.savedAt}</td>
    <td style="white-space:nowrap"><button class="btn btn-sm btn-primary" onclick="loadSaved(${x.id})">載入</button>
      <button class="btn btn-sm" onclick="deleteSaved(${x.id})">刪除</button></td></tr>`).join('')
    ||'<tr><td colspan="5" class="muted">尚無暫存清單。在「比對並更新」第 ③ 步按「暫存清單」即可保存。</td></tr>';
}
function loadSaved(id){location.href='compare.html?load='+id;}
function deleteSaved(id){
  const list=loadStore(),x=list.find(v=>v.id===id);
  askConfirm('刪除暫存清單','確定刪除「'+x.name+'」？刪除後無法復原。','刪除',()=>{
  putStore(list.filter(v=>v.id!==id));renderSaved();toast('已刪除「'+x.name+'」');});
}
renderSaved();
