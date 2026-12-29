/* 比對第三步：對收集清單執行（產生 SQL 檔案、執行更新、套用到 YAML、Commit） */
const NO_TX_DDL=t=>/MySQL|Oracle/i.test(t);
// 需手動處理的項目不論比對目標是什麼都不執行，並各自存成一個 SQL 檔案
const autoSel=()=>selected().filter(d=>!d.hand),handSel=()=>selected().filter(d=>d.hand);
const noTxItems=()=>autoSel().filter(d=>d.noTx);
function txOption(t){
  if(NO_TX_DDL(t))return `<div class="notice" style="margin-top:12px">此資料庫的 DDL 會自動 commit，無法以交易 Rollback。執行前會先備份目標中受影響物件的現有定義並產生還原腳本；失敗時可執行還原腳本，把已執行的語句依相反順序復原。</div>
    <div class="field"><label>還原腳本預覽（執行失敗時使用）</label><div class="files" style="max-height:120px">${esc(restoreScript(autoSel()))}</div></div>`;
  if(noTxItems().length)return '<div class="notice red" style="margin-top:12px">清單含有不能在交易中執行的項目：'+noTxItems().map(d=>d.name+'.'+d.item).join('、')+'。請移出清單後再執行。</div>';
  return '<div class="notice" style="margin-top:12px">所有語句在同一個交易中執行；任何一條失敗時，可選擇 Rollback 全部，或 Commit 已成功的語句。</div>';
}
const blockedExec=t=>!NO_TX_DDL(t)&&noTxItems().length>0;
// 還原腳本：依執行的相反順序，把每一項還原成目標原本的狀態
function restoreOf(d){
  const kw={View:'VIEW',Procedure:'PROCEDURE',Function:'FUNCTION',Trigger:'TRIGGER',Type:'TYPE',Package:'PACKAGE',Sequence:'SEQUENCE'}[d.obj];
  if(d.obj==='Table'){
    if(d.item==='（資料表）')return `DROP TABLE ${d.name};`;
    if(d.item.startsWith('IX_'))return `DROP INDEX ${d.item} ON ${d.name};`;
    if(d.item.includes('全文檢索'))return `DROP FULLTEXT INDEX ON ${d.name};`;
    if(d.rk==='新增')return `ALTER TABLE ${d.name} DROP COLUMN ${d.item};`;
    return `ALTER TABLE ${d.name} MODIFY ${d.item} ${d.bv};`;
  }
  if(d.rk==='新增')return `DROP ${kw} ${d.name};`;
  return `-- 還原 ${d.name} 為目標原定義\n`+(d.defB||`CREATE OR REPLACE ${kw} ${d.name} ...`).replace(/^CREATE /,'CREATE OR REPLACE ')+';';
}
const restoreScript=list=>[...list].reverse().map(restoreOf).join('\n');
const DIR={Table:'tables',View:'views',Procedure:'procedures',Function:'functions',Trigger:'triggers',Type:'types',Package:'packages',Sequence:'sequences'};
const FST={'新增':['Added','ready'],'刪除':['Deleted','risk'],'修改':['Modified','']};
const fileOf=d=>DIR[d.obj]+'/'+d.name+'.yaml';
// compare.html#case 示範收集的 ORDERS 與 YAML 資料夾現有的 Orders 只差大小寫
const caseDemo=()=>location.hash==='#case';
const caseRow=()=>caseDemo()?'<tr><td>tables/ORDERS.yaml<br>tables/Orders.yaml</td><td style="color:var(--yellow)">選擇保留一個</td></tr>':'';
const fileTable=sel=>'<table style="margin-top:12px"><thead><tr><th>檔案</th><th>狀態</th></tr></thead><tbody>'+
  sel.map(d=>`<tr><td>${fileOf(d)}</td><td class="${FST[d.kind][1]}" style="${FST[d.kind][1]?'':'color:var(--yellow)'}">${FST[d.kind][0]}</td></tr>`).join('')+caseRow()+'</tbody></table>';
const ACT={
  sql:{title:'產生 SQL 檔案',label:'資料庫類型',go:'產生檔案',
       opts:()=>['SQL Server','PostgreSQL','MySQL / MariaDB','Oracle'],
       desc:n=>`依清單順序產生 ${n} 段 SQL。`,
       extra:()=>sqlExtra()},
  exec:{title:'執行更新',label:'資料庫連線',go:'執行',danger:true,
       opts:()=>[srcOf('B').val],
       desc:()=>`依清單順序執行 ${autoSel().length} 條語句`+(selected().some(d=>d.kind==='刪除')?`，其中 <strong style="color:var(--red)">${selected().filter(d=>d.kind==='刪除').length} 條 DROP</strong>`:'')+'。'+(handSel().length?`需手動處理的 ${handSel().length} 個項目不會執行。`:''),
       extra:t=>(/production/i.test(t)?'<div class="notice red">目標是正式環境（Production），請再次確認清單內容與順序。</div>':'')+
         txOption(t)+`<div class="field">${pwField(connName(t),'actPw')}</div><div class="field"><label>請輸入連線名稱以確認</label><input type="text" id="cfInput" placeholder="${t.split(' · ')[0]}" oninput="checkConfirm()"></div>`},
  apply:{title:'套用到 YAML',label:'YAML 資料夾',go:'套用',
       opts:()=>['目前專案 YAML（D:\\Projects\\ERP\\Schema）','指定其他資料夾...'],
       desc:n=>`把清單中 ${n} 個物件的基準定義寫入 YAML 資料夾，異動以下檔案：`,
       extra:t=>(t==='指定其他資料夾...'?'<div class="field" style="display:flex;gap:8px"><input type="text" placeholder="YAML 資料夾路徑" style="flex:1"><button class="btn">瀏覽…</button></div>':'')+fileTable(selected())},
  commit:{title:'Commit',label:'Repository',go:'套用並 Commit',
       opts:()=>['D:\\Projects\\ERP（YAML：Schema）'],
       desc:n=>`把清單中 ${n} 個物件套用到專案 YAML，並 commit 以下檔案：`,
       extra:()=>fileTable(selected())+`<div class="field"><label>Commit Message</label><textarea rows="3" style="resize:none" oninput="document.getElementById('actGo').disabled=!this.value.trim();autoGrow(this)">依比對結果更新 schema（${srcOf('A').val}）</textarea></div>`}
};
let act=null,sqlMode='single';
// 檔名：順序_物件類型_物件[_項目類型_項目[_屬性]]，由工具執行與需手動處理各自編號
const slug=d=>(d.obj+'_'+d.name+(whole(d)?'':'_'+typeFile(d)+'_'+(d.part?d.item.split('（')[0]+'_'+d.part:d.item))).replace(/[^\w.]+/g,'_').replace(/_+$/,'');
const sqlFile=d=>String((d.hand?handSel():autoSel()).indexOf(d)+1).padStart(3,'0')+'_'+slug(d)+'.sql';
const autoFiles=()=>!autoSel().length?[]:sqlMode==='single'?['update_20261218.sql']:autoSel().map(sqlFile);
function sqlExtra(){
  const files=autoFiles(),hand=handSel().map(sqlFile);
  return `<div class="field"><label>輸出方式</label><div class="radio">
      <label><input type="radio" name="sqlMode" ${sqlMode==='single'?'checked':''} onchange="sqlMode='single';actChanged()">集中在同一個檔案</label>
      <label><input type="radio" name="sqlMode" ${sqlMode==='each'?'checked':''} onchange="sqlMode='each';actChanged()">一個項目一個檔案</label></div></div>
    <div class="field"><label>${sqlMode==='single'?'存檔位置':'存放資料夾'}</label><input type="text" value="D:\\Projects\\ERP\\sql${sqlMode==='single'?'\\update_20261218.sql':'\\update_20261218\\'}"></div>
    <div class="field"><label>將產生 ${files.length} 個檔案${sqlMode==='each'?'（檔名前綴為清單順序）':''}</label><div class="files">${files.join('\n')}</div></div>`+
    (hand.length?`<div class="notice" style="margin-top:14px">需手動處理的 ${hand.length} 個項目會各自存成檔案，不會合併，請自行執行。</div>
    <div class="field"><label>需手動處理的存放資料夾</label><input type="text" value="D:\\Projects\\ERP\\sql\\update_20261218_manual\\"></div>
    <div class="field"><label>將產生 ${hand.length} 個檔案</label><div class="files">${hand.join('\n')}</div></div>`:'');
}
function openAction(k){
  if(!selected().length){toast('收集清單是空的，請回到差異勾選');return;}
  if(isDirty()){toast('請先暫存收集清單');return;}
  act=k;const a=ACT[k];
  document.getElementById('actTitle').textContent=a.title;
  document.getElementById('actDesc').innerHTML=a.desc(selected().length+(caseDemo()&&(k==='apply'||k==='commit')?1:0));
  document.getElementById('actTargetLabel').textContent=a.label;
  // 預設帶入比對兩端中類型相符的一方
  const opts=a.opts(),pre=[srcOf('B').val,srcOf('A').val].find(v=>opts.includes(v));
  document.getElementById('actTarget').innerHTML=opts.map(o=>`<option ${o===pre?'selected':''}>${o}</option>`).join('');
  document.getElementById('actTarget').disabled=k==='exec';
  const go=document.getElementById('actGo');go.textContent=a.go;go.className='btn '+(a.danger?'btn-danger':'btn-primary');
  actChanged();
  document.getElementById('actBg').classList.add('show');
}
function actChanged(){
  const t=document.getElementById('actTarget').value;
  document.getElementById('actExtra').innerHTML=ACT[act].extra(t);
  document.getElementById('actGo').disabled=act==='exec';
  if(act==='exec'&&blockedExec(t))document.getElementById('cfInput').disabled=true;
}
function checkConfirm(){const t=document.getElementById('actTarget').value;document.getElementById('actGo').disabled=blockedExec(t)||(!PW.has(connName(t))&&!document.getElementById('actPwIn')?.value)||document.getElementById('cfInput').value.trim()!==document.getElementById('actTarget').value.split(' · ')[0];}
function closeAction(){document.getElementById('actBg').classList.remove('show');}
function runAction(){
  if(caseDemo()&&(act==='apply'||act==='commit')){askKeep([{type:'Table',options:[{name:'ORDERS',from:'收集清單',cols:{ID:'NUMBER(10) NOT NULL',ORDER_DATE:'DATE NOT NULL',TOTAL:'NUMBER(18,4)',REMARK:'NVARCHAR2(200)','Primary Key':'PK_ORDERS (ID)','Index IX_ORDERS_DATE':'(ORDER_DATE)'}},{name:'Orders',from:'YAML 資料夾現有',cols:{ID:'NUMBER(10) NOT NULL',ORDER_DATE:'DATE NOT NULL',TOTAL:'NUMBER(18,2)',STATUS:'VARCHAR2(10)','Primary Key':'PK_ORDERS_2 (ID)'}}]}],picked=>finishAction(picked[0]));return;}
  finishAction();
}
function finishAction(kept){
  const t=document.getElementById('actTarget').value,n=selected().length;
  if(act==='exec'&&badPw(connName(t),'actPw')){closeAction();showResult(ACT[act].title+' 結果','<span class="ng">無法執行</span>','<div class="notice red">登入失敗：密碼錯誤</div>');return;}
  if(act==='exec')takePw(connName(t),'actPw');
  closeAction();
  if(act==='exec')return execute(t,!NO_TX_DDL(t));
  const msg={sql:`已產生 ${autoFiles().length+handSel().length} 個 SQL 檔案（${t}）`,apply:`已套用 ${n} 個檔案到 YAML`,commit:`已套用並 commit ${n} 個檔案`}[act];
  if(act==='sql'){
    const fs=[...autoFiles().map(f=>sqlMode==='single'?f:'update_20261218\\'+f),...handSel().map(d=>'update_20261218_manual\\'+sqlFile(d))];
    showResult('產生 SQL 檔案 結果',`<span class="ok">完成 ${fs.length}</span>`,fs.map(f=>`<div class="result-row"><span class="ok">✓</span><code>${f}</code></div>`).join(''));
    toast(msg);return;
  }
  showResult(ACT[act].title+' 結果',`<span class="ok">完成 ${n+(kept==='ORDERS'?2:0)}</span>`+(act==='commit'?'　<span class="muted">commit 4f57326</span>':''),selected().map(d=>`<div class="result-row"><span class="ok">✓</span><code>${fileOf(d)}</code></div>`).join('')+(kept==='ORDERS'?['tables/Orders.yaml','tables/ORDERS.yaml'].map(f=>`<div class="result-row"><span class="ok">✓</span><code>${f}</code></div>`).join(''):''));
  toast(msg);
}
function showResult(title,sum,body){
  document.getElementById('resultTitle').textContent=title;
  document.getElementById('resultSummary').innerHTML=sum;
  document.getElementById('resultBody').innerHTML=body;
  const p=document.getElementById('resultPanel');p.style.display='';p.scrollIntoView({behavior:'smooth'});
}
let lastExec=null;
function execute(target,tx){
  const sel=autoSel(),failIdx=sel.findIndex(d=>d.name==='dbo.Product');
  lastExec={target,tx,sel,hand:handSel(),failIdx,state:failIdx<0?'done':(tx?'pending':'restorePending')};
  renderExec();
}
function renderExec(){
  const {target,tx,sel,hand,failIdx,state}=lastExec;
  const what=d=>`<span style="width:240px;flex-shrink:0;overflow-wrap:anywhere">${d.obj} ${d.name}${whole(d)?'':` / ${typeOf(d)} ${d.item}`}</span>`;
  const rows=sel.map((d,i)=>{
    let st;
    if(failIdx>=0&&i>failIdx)st='<span class="muted">– 未執行</span>';
    else if(i===failIdx)st='<span class="ng">✕ 失敗</span>';
    else if(state==='rolledback')st='<span class="muted">↶ 已 Rollback</span>';
    else if(state==='restored')st='<span class="muted">↶ 已還原</span>';
    else st='<span class="ok">✓ 成功</span>';
    return `<div class="result-row"><span style="width:90px;flex-shrink:0">${st}</span>${what(d)}<code>${d.sql.split('\n')[0]} …</code></div>`+
      (i===failIdx?`<div class="notice red" style="margin:0 0 6px">ALTER TABLE ALTER COLUMN 失敗：The object 'DF_Product_Price' is dependent on column 'Price'.</div>`:'');
  }).join('');
  const okN=failIdx<0?sel.length:failIdx;
  let head='',sum;
  if(state==='done'){sum=`<span class="ok">全部成功 ${okN}</span>`;}
  else if(state==='pending'){
    sum=`<span class="ng">第 ${failIdx+1} 條失敗</span>`;
    head=`<div class="notice red" style="margin:0 0 12px;display:flex;align-items:center;gap:10px;flex-wrap:wrap">
      <span style="flex:1">執行已停在第 ${failIdx+1} 條。交易尚未 commit，前 ${okN} 條已成功的語句尚未生效。</span>
      <button class="btn btn-danger" onclick="finishTx('rolledback')">Rollback 全部</button>
      <button class="btn" onclick="finishTx('partial')">Commit 已成功的 ${okN} 條</button></div>`;
  }
  else if(state==='rolledback'){sum='<span class="muted">已 Rollback，資料庫維持執行前狀態</span>';}
  else if(state==='partial'){sum=`<span class="ok">已 commit ${okN} 條</span>　<span class="ng">失敗 1</span>　<span class="muted">未執行 ${sel.length-okN-1}</span>`;}
  else if(state==='restorePending'){
    sum=`<span class="ng">第 ${failIdx+1} 條失敗</span>`;
    head=`<div class="notice red" style="margin:0 0 12px">
      <div style="display:flex;align-items:center;gap:10px;flex-wrap:wrap"><span style="flex:1">執行已停在第 ${failIdx+1} 條。此資料庫的 DDL 會自動 commit，前 ${okN} 條已經生效。</span>
      <button class="btn btn-danger" onclick="finishTx('restored')">執行還原腳本</button>
      <button class="btn" onclick="finishTx('kept')">保留已執行的 ${okN} 條</button></div>
      <div class="files" style="margin-top:10px;background:#fff">${esc(restoreScript(sel.slice(0,okN)))}</div></div>`;
  }
  else if(state==='restored'){sum='<span class="muted">已執行還原腳本，結構已回到執行前狀態</span>';
}
  else {sum=`<span class="ok">已保留 ${okN} 條</span>　<span class="ng">失敗 1</span>　<span class="muted">未執行 ${sel.length-okN-1}</span>`;}
  showResult('執行更新結果（'+target+(tx?'，交易模式':'，還原腳本模式')+'）',sum+(hand.length?`　<span style="color:var(--yellow)">需手動處理 ${hand.length}</span>`:''),head+rows+
    hand.map(d=>`<div class="result-row"><span style="width:90px;flex-shrink:0;color:var(--yellow)">– 需手動處理</span>${what(d)}<button class="btn btn-sm" onclick="toast('已複製 ${d.item} 的 SQL')">複製 SQL</button></div>`).join(''));
}
function finishTx(st){lastExec.state=st;renderExec();toast({rolledback:'已 Rollback',partial:'已 commit 成功的語句',restored:'已執行還原腳本',kept:'已保留執行結果'}[st]);}
