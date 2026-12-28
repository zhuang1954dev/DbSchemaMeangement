/* 比對第二步：檢視差異並勾選（schema-compare.md） */
/* ---------- 差異 ---------- */
const BASE_DIFF=[
  {id:1,kind:'新增',obj:'Table',name:'dbo.OrderHistory',desc:'新增資料表',status:'ok',on:true,
   a:'Id         int NOT NULL，描述：歷程編號\nOrderId    int NOT NULL，描述：訂單編號\nCreatedAt  datetime2 NOT NULL',b:'（不存在）',note:'目標沒有此資料表，將建立。',
   sql:'CREATE TABLE OrderHistory (\n    Id INT NOT NULL PRIMARY KEY,\n    OrderId INT NOT NULL,\n    CreatedAt DATETIME2 NOT NULL\n);\nDECLARE @schema sysname = SCHEMA_NAME(); EXEC sys.sp_addextendedproperty @name = N\'MS_Description\', @value = N\'歷程編號\', @level0type = N\'SCHEMA\', @level0name = @schema, @level1type = N\'TABLE\', @level1name = N\'OrderHistory\', @level2type = N\'COLUMN\', @level2name = N\'Id\';\nDECLARE @schema sysname = SCHEMA_NAME(); EXEC sys.sp_addextendedproperty @name = N\'MS_Description\', @value = N\'訂單編號\', @level0type = N\'SCHEMA\', @level0name = @schema, @level1type = N\'TABLE\', @level1name = N\'OrderHistory\', @level2type = N\'COLUMN\', @level2name = N\'OrderId\';',precision:true},
  {id:2,kind:'修改',obj:'Table',name:'dbo.Customer',desc:'新增 Email 欄位',status:'ok',on:true,
   a:'CustomerId   int\nCustomerName nvarchar(100)\nEmail        nvarchar(200)\nCreatedAt    datetime2',b:'CustomerId   int\nCustomerName nvarchar(100)\nCreatedAt    datetime2',
   note:'新增欄位：Email，型別 nvarchar(200)，允許 NULL。',sql:'ALTER TABLE Customer\nADD Email NVARCHAR(200) NULL;\nDECLARE @schema sysname = SCHEMA_NAME(); EXEC sys.sp_addextendedproperty @name = N\'MS_Description\', @value = N\'客戶電子郵件\', @level0type = N\'SCHEMA\', @level0name = @schema, @level1type = N\'TABLE\', @level1name = N\'Customer\', @level2type = N\'COLUMN\', @level2name = N\'Email\';'},
  {id:3,kind:'修改',obj:'Table',name:'dbo.Product',desc:'Price 型別變更',status:'ok',on:true,
   a:'Price  decimal(18,4)',b:'Price  decimal(18,2)',note:'Price：decimal(18,2) → decimal(18,4)。',sql:'ALTER TABLE Product\nALTER COLUMN Price DECIMAL(18,4) NOT NULL;'},
  {id:4,kind:'刪除',obj:'Table',name:'dbo.TempData',desc:'基準不存在',status:'risk',on:true,
   a:'（不存在）',b:'Id    int\nData  nvarchar(max)',note:'基準沒有此資料表，將刪除，資料會一併消失。',sql:'DROP TABLE TempData;'},
  {id:5,kind:'修改',obj:'View',name:'dbo.vw_Order',desc:'定義文字不同',status:'ok',on:false,
   a:'SELECT o.Id, o.Total, c.Email\nFROM Orders o JOIN Customer c ...',b:'SELECT o.Id, o.Total\nFROM Orders o',note:'View 定義保留基準原始文字。',sql:'ALTER VIEW dbo.vw_Order AS\nSELECT o.Id, o.Total, c.Email\nFROM Orders o JOIN Customer c ON c.CustomerId = o.CustomerId;'},
  {id:6,kind:'修改',obj:'Table',name:'dbo.EventLog',desc:'timestamp 型別轉換',status:'manual',on:false,
   a:'RowVer  timestamp',b:'RowVer  bytea',note:'timestamp（rowversion）無法自動轉換到目標型別。',reason:'timestamp 型別無法自動轉換'},
  {id:7,kind:'新增',obj:'Procedure',name:'dbo.sp_CreateOrder',desc:'新增 Stored Procedure',status:'ok',on:false,
   a:'CREATE PROCEDURE dbo.sp_CreateOrder ...',b:'（不存在）',note:'Procedure 保留基準原始定義。',sql:'CREATE PROCEDURE dbo.sp_CreateOrder\n    @CustomerId INT\nAS\nBEGIN\n    ...\nEND;'},
  {id:8,kind:'修改',obj:'Function',name:'dbo.fn_GetOrderTotal',desc:'定義不同',status:'ok',on:false,
   a:'CREATE FUNCTION dbo.fn_GetOrderTotal(@OrderId INT) RETURNS DECIMAL(18,2) ...',b:'（不存在）',note:'Function 保留基準原始定義。',
   sql:'CREATE FUNCTION dbo.fn_GetOrderTotal(@OrderId INT)\nRETURNS DECIMAL(18,2)\nAS\nBEGIN\n    ...\nEND;'},
  {id:9,kind:'修改',obj:'Table',name:'dbo.Orders',desc:'新增索引 IX_Orders_CustomerId',status:'ok',on:false,
   a:'INDEX IX_Orders_CustomerId (CustomerId)',b:'（無索引）',note:'新增索引 IX_Orders_CustomerId。',
   sql:'CREATE INDEX IX_Orders_CustomerId\nON Orders (CustomerId);'},
  {id:10,kind:'修改',obj:'Table',name:'dbo.Customer',desc:'CustomerName 長度 100 → 150',status:'ok',on:false,
   a:'CustomerName nvarchar(150)',b:'CustomerName nvarchar(100)',note:'CustomerName：nvarchar(100) → nvarchar(150)。',
   sql:'ALTER TABLE Customer\nALTER COLUMN CustomerName NVARCHAR(150) NOT NULL;\nDECLARE @schema sysname = SCHEMA_NAME(); EXEC sys.sp_updateextendedproperty @name = N\'MS_Description\', @value = N\'客戶名稱\', @level0type = N\'SCHEMA\', @level0name = @schema, @level1type = N\'TABLE\', @level1name = N\'Customer\', @level2type = N\'COLUMN\', @level2name = N\'CustomerName\';'},
  {id:11,kind:'修改',obj:'Table',name:'dbo.Orders',desc:'新增 Status 欄位',status:'ok',on:false,
   a:'Status  tinyint NOT NULL DEFAULT 0',b:'（無此欄位）',note:'新增欄位：Status，型別 tinyint，預設 0。',
   sql:'ALTER TABLE Orders\nADD Status TINYINT NOT NULL DEFAULT 0;'},
  {id:12,kind:'修改',obj:'Procedure',name:'dbo.sp_UpdateStock',desc:'定義不同',status:'ok',on:false,note:'Procedure 保留基準原始定義。',
   sql:'ALTER PROCEDURE dbo.sp_UpdateStock\n    @ProductId INT, @Qty INT, @UserId INT\nAS\n...'},
  {id:13,kind:'修改',obj:'Table',name:'dbo.Product',desc:'新增全文檢索索引',status:'ok',on:false,noTx:true,
   a:'FULLTEXT INDEX ON (ProductName)',b:'（無全文檢索索引）',note:'CREATE FULLTEXT INDEX 不能在交易中執行。',
   sql:'CREATE FULLTEXT INDEX ON Product (ProductName)\nKEY INDEX PK_Product;'},
  // hand：目標是資料庫時需手動處理，工具只產生 SQL，不執行
  {id:14,kind:'修改',obj:'Table',name:'dbo.Orders',desc:'IX_Date 排序不同',status:'ok',on:true,hand:'排序不同，要刪除並重建 index',
   a:'INDEX IX_Date (OrderDate DESC)',b:'INDEX IX_Date (OrderDate)',note:'IX_Date：ASC → DESC。',
   sql:'-- 需手動處理：排序不同，要刪除並重建 index\nDROP INDEX IX_Date ON Orders;\nCREATE INDEX IX_Date ON Orders (OrderDate DESC);'},
  {id:15,kind:'修改',obj:'Table',name:'dbo.OrderDetail',desc:'Amount 運算式不同',status:'ok',on:true,hand:'運算式不同，要刪除並重建欄位',
   a:'Amount AS (Qty * Price * 1.05)',b:'Amount AS (Qty * Price)',note:'Amount 運算式不同。',
   sql:'-- 需手動處理：運算式不同，要刪除並重建欄位\n-- 確認後取消以下兩行的註解再執行\n-- ALTER TABLE OrderDetail DROP COLUMN Amount;\n-- ALTER TABLE OrderDetail ADD Amount AS (Qty * Price * 1.05);'},
  {id:18,kind:'修改',obj:'Table',name:'dbo.Orders',desc:'IX_Customer INCLUDE 欄位不同',status:'ok',on:false,
   a:'INDEX IX_Customer (CustomerId) INCLUDE (OrderDate, Total)',b:'INDEX IX_Customer (CustomerId) INCLUDE (OrderDate)',note:'IX_Customer：INCLUDE 增加 Total。',
   sql:'DROP INDEX IX_Customer ON Orders;\nCREATE INDEX IX_Customer ON Orders (CustomerId) INCLUDE (OrderDate, Total);'},
  {id:19,kind:'修改',obj:'Table',name:'dbo.Orders',desc:'IX_Status INCLUDE 順序不同',status:'ok',on:false,hand:'INCLUDE 順序不同，要刪除並重建 index',
   a:'INDEX IX_Status (Status) INCLUDE (OrderDate, Total)',b:'INDEX IX_Status (Status) INCLUDE (Total, OrderDate)',note:'IX_Status：INCLUDE 只有順序不同。',
   sql:'-- 需手動處理：INCLUDE 順序不同，要刪除並重建 index\nDROP INDEX IX_Status ON Orders;\nCREATE INDEX IX_Status ON Orders (Status) INCLUDE (OrderDate, Total);'},
  // 同一個欄位有兩種差異：可由工具修改的與需手動處理的拆成兩列；part 為 SQL 檔名的結尾
  {id:16,kind:'修改',obj:'Table',name:'dbo.Customer',desc:'Id 描述不同',status:'ok',on:true,part:'Description',
   a:'Id 描述：客戶編號',b:'Id 描述：編號',note:'Id 描述：編號 → 客戶編號。',
   sql:'DECLARE @schema sysname = SCHEMA_NAME(); EXEC sys.sp_updateextendedproperty @name = N\'MS_Description\', @value = N\'客戶編號\', @level0type = N\'SCHEMA\', @level0name = @schema, @level1type = N\'TABLE\', @level1name = N\'Customer\', @level2type = N\'COLUMN\', @level2name = N\'Id\';'},
  {id:17,kind:'修改',obj:'Table',name:'dbo.Customer',desc:'Id IDENTITY 不同',status:'ok',on:true,part:'IDENTITY',hand:'IDENTITY 不同，要在 SSMS 重建 table',
   a:'Id int IDENTITY(1,1)',b:'Id int',note:'Id IDENTITY：無 → (1,1)。',
   sql:'-- 需手動處理：IDENTITY 不同，要在 SSMS 重建 table\n-- 1. 在 SSMS 對 Customer 按右鍵，選「設計」\n-- 2. 選 Id，將「識別規格」改為「是」，識別值種子 1、識別值增量 1\n-- 3. 按右鍵選「產生變更指令碼」，確認內容後再儲存'}
];
// 程式物件的完整定義（基準 / 目標）
const DEF={
  5:[`CREATE VIEW dbo.vw_Order AS
SELECT o.Id, o.Total, c.Email
FROM Orders o
JOIN Customer c ON c.CustomerId = o.CustomerId
WHERE o.Status <> 9`,
`CREATE VIEW dbo.vw_Order AS
SELECT o.Id, o.Total
FROM Orders o
WHERE o.Status <> 9`],
  8:[`CREATE FUNCTION dbo.fn_GetOrderTotal(@OrderId INT)
RETURNS DECIMAL(18,4)
AS
BEGIN
    RETURN (SELECT SUM(Qty * Price) FROM OrderDetail WHERE OrderId = @OrderId AND IsDeleted = 0 AND Status IN (1, 2, 3));
END`,
`CREATE FUNCTION dbo.fn_GetOrderTotal(@OrderId INT)
RETURNS DECIMAL(18,2)
AS
BEGIN
    RETURN (SELECT SUM(Qty * UnitPrice) FROM OrderDetail WHERE OrderId = @OrderId AND IsDeleted = 0 AND Status IN (1, 2));
END`],
  12:[`CREATE PROCEDURE dbo.sp_UpdateStock
    @ProductId INT, @Qty INT, @UserId INT
AS
BEGIN
    UPDATE Product SET Stock = Stock - @Qty WHERE ProductId = @ProductId;
    INSERT INTO StockLog (ProductId, Qty, UserId) VALUES (@ProductId, @Qty, @UserId);
END`,
`CREATE PROCEDURE dbo.sp_UpdateStock
    @ProductId INT, @Qty INT
AS
BEGIN
    UPDATE Product SET Stock = Stock - @Qty WHERE ProductId = @ProductId;
END`]
};
// 每筆差異：項目、基準值、目標值、該列比對結果
const CELL={
  1:['（資料表）','存在（3 欄）','不存在','新增'],
  2:['Email','nvarchar(200) NULL','—','新增'],
  3:['Price','decimal(18,4)','decimal(18,2)','修改'],
  4:['（資料表）','不存在','存在（2 欄）','刪除'],
  5:['（定義）','','','修改'],
  6:['RowVer','timestamp','bytea','修改'],
  7:['（定義）','存在','不存在','新增'],
  8:['（定義）','','','修改'],
  9:['IX_Orders_CustomerId','INDEX (CustomerId)','—','新增'],
  10:['CustomerName','nvarchar(150)','nvarchar(100)','修改'],
  11:['Status','tinyint NOT NULL DEFAULT 0','—','新增'],
  12:['（定義）','','','修改'],
  13:['FT_Product（全文檢索）','FULLTEXT (ProductName)','—','新增'],
  14:['IX_Date','INDEX (OrderDate DESC)','INDEX (OrderDate)','修改'],
  18:['IX_Customer','INDEX (CustomerId) INCLUDE (OrderDate, Total)','INDEX (CustomerId) INCLUDE (OrderDate)','修改'],
  19:['IX_Status','INDEX (Status) INCLUDE (OrderDate, Total)','INDEX (Status) INCLUDE (Total, OrderDate)','修改'],
  15:['Amount','AS (Qty * Price * 1.05)','AS (Qty * Price)','修改'],
  16:['Id（描述）','客戶編號','編號','修改'],
  17:['Id（IDENTITY）','(1,1)','無','修改']
};
/* ---- 定義文字差異：逐行 LCS，成對修改的行再標出字元差異 ---- */
function lineOps(a,b){
  const A=a.split('\n'),B=b.split('\n'),n=A.length,m=B.length,L=[...Array(n+1)].map(()=>Array(m+1).fill(0));
  for(let i=n-1;i>=0;i--)for(let j=m-1;j>=0;j--)L[i][j]=A[i]===B[j]?L[i+1][j+1]+1:Math.max(L[i+1][j],L[i][j+1]);
  const ops=[];let i=0,j=0;
  while(i<n||j<m){
    if(i<n&&j<m&&A[i]===B[j]){ops.push({t:'=',a:A[i++],b:B[j++]});}
    else if(j<m&&(i>=n||L[i][j+1]>=L[i+1][j])){ops.push({t:'+',b:B[j++]});}
    else ops.push({t:'-',a:A[i++]});
  }
  // 相鄰的 - / + 配成「修改」
  const out=[];
  for(let k=0;k<ops.length;k++){
    if(ops[k].t!=='='){
      const del=[],add=[];
      while(k<ops.length&&ops[k].t!=='='){(ops[k].t==='-'?del:add).push(ops[k]);k++;}
      k--;
      for(let x=0;x<Math.max(del.length,add.length);x++)out.push({t:'~',a:del[x]?.a,b:add[x]?.b});
    }else out.push(ops[k]);
  }
  return out;
}
function mark(x,y){
  if(x==null)return null;if(y==null)return `<mark>${esc(x)}</mark>`;
  let p=0;while(p<x.length&&p<y.length&&x[p]===y[p])p++;
  let q=0;while(q<x.length-p&&q<y.length-p&&x[x.length-1-q]===y[y.length-1-q])q++;
  const mid=x.slice(p,x.length-q);
  return esc(x.slice(0,p))+(mid?`<mark>${esc(mid)}</mark>`:'')+esc(x.slice(x.length-q));
}
function defHtml(a,b,onlyChanged){
  const ops=lineOps(a,b),A=[],B=[];let gap=false;
  ops.forEach(o=>{
    if(o.t==='='){ if(onlyChanged){gap=true;return;} A.push(`<div class="ln">${esc(o.a)||' '}</div>`);B.push(`<div class="ln">${esc(o.b)||' '}</div>`);return;}
    if(onlyChanged&&gap&&A.length){A.push('<div class="ln gap">⋯</div>');B.push('<div class="ln gap">⋯</div>');}gap=false;
    const ma=mark(o.a,o.b),mb=mark(o.b,o.a);
    A.push(ma==null?'<div class="ln none"> </div>':`<div class="ln hl-a">${ma}</div>`);
    B.push(mb==null?'<div class="ln none"> </div>':`<div class="ln hl-b">${mb}</div>`);
  });
  return [A.join(''),B.join('')];
}
let DIFF=BASE_DIFF;
// Table 不支援 DROP TABLE / TRUNCATE TABLE：整張資料表的刪除差異不能收集
BASE_DIFF.forEach(d=>{if(d.obj==='Table'&&d.kind==='刪除'){d.status='unsupported';d.on=false;d.reason='Table 不支援 DROP TABLE / TRUNCATE TABLE';d.note='目標有、基準沒有的資料表。工具不產生 DROP TABLE / TRUNCATE TABLE，需要刪除時請自行處理。';}});
// 目標 YAML 多出來的 sequence（delfile）：標示需手動處理，但不能勾選
const blocked=d=>d.status==='manual'||d.status==='unsupported'||d.status==='delfile';
DIFF.forEach(d=>{const c=CELL[d.id];d.item=c[0];d.av=c[1];d.bv=c[2];d.rk=c[3];
  if(DEF[d.id]){d.defA=DEF[d.id][0];d.defB=DEF[d.id][1];d.a=d.defA;d.b=d.defB;}});
// 目標是 YAML 時可以直接寫入，不標示需手動處理
const isHand=d=>!!d.hand&&isDbSrc(srcOf('B'));
const KIND_CLS={'新增':'add','刪除':'delete','修改':'modify'};
// 目標是空的 YAML 資料夾：基準的每個物件都是「新增」
let EMPTY_DIFF=null;
function emptyDiff(){
  if(EMPTY_DIFF)return EMPTY_DIFF;
  const seen=new Set();EMPTY_DIFF=[];
  BASE_DIFF.forEach(d=>{
    if(seen.has(d.name)||d.av==='不存在')return;seen.add(d.name);
    const tbl=d.obj==='Table';
    EMPTY_DIFF.push({id:100+EMPTY_DIFF.length,kind:'新增',rk:'新增',obj:d.obj,name:d.name,item:tbl?'（資料表）':'（定義）',av:'存在',bv:'不存在',
      status:'ok',on:false,a:d.defA||'（基準定義）',b:'（不存在）',note:'目標 YAML 資料夾沒有此物件，將新增。',
      sql:`-- 寫入 ${d.name} 的完整定義`});
  });
  return EMPTY_DIFF;
}
const targetEmpty=()=>!!srcOf('B').info[3];
// compare.html#oracle 示範 Oracle 的 Sequence 與 Package，基準與目標都是 YAML
const PKG=(body,spec='  FUNCTION NEXT_ID RETURN NUMBER;')=>`CREATE OR REPLACE PACKAGE PKG_ORDER AS
${spec}
END;
/
CREATE OR REPLACE PACKAGE BODY PKG_ORDER AS
  FUNCTION NEXT_ID RETURN NUMBER IS
  BEGIN
    RETURN ${body};
  END;
END;`;
const ORACLE_DIFF=[
  {id:201,rk:'新增',obj:'Sequence',name:'SEQ_ORDER',start:1,defA:'CREATE SEQUENCE "SEQ_ORDER" MINVALUE 1 MAXVALUE 99999 INCREMENT BY 1 CACHE 20 NOCYCLE NOORDER',defB:''},
  {id:202,rk:'刪除',obj:'Sequence',name:'SEQ_OLD',status:'delfile',reason:'需手動處理：工具不會刪除 sequence，請自行刪除 sequences/SEQ_OLD.yaml。',defA:'',defB:'CREATE SEQUENCE "SEQ_OLD" MINVALUE 1 MAXVALUE 99999 INCREMENT BY 1 CACHE 20 NOCYCLE NOORDER'},
  {id:203,rk:'修改',obj:'Package',name:'PKG_ORDER',defA:PKG('SEQ_ORDER.NEXTVAL'),defB:PKG('SEQ_OLD.NEXTVAL')},
  {id:204,rk:'新增',obj:'Trigger',name:'TRG_ORDER',defA:'CREATE OR REPLACE TRIGGER TRG_ORDER BEFORE INSERT ON ORDERS FOR EACH ROW\nBEGIN\n  :NEW.ID := SEQ_ORDER.NEXTVAL;\nEND;',defB:''}
].map(d=>({status:'ok',on:false,kind:d.rk,item:'（定義）',av:'',bv:'',a:d.defA,b:d.defB,sql:d.obj==='Sequence'?d.defA+';':d.defA+'\n/',...d}));
const oracleDemo=()=>location.hash==='#oracle';
// compare.html#type：修改 SQL Server 的 Type。目標是資料庫時一併重建使用它的物件；目標是 YAML 時不知道哪些物件使用它
const ALIAS=(name,n)=>`CREATE TYPE [dbo].[${name}] FROM varchar(${n}) NULL`;
const TYPE_DIFF=[
  {id:301,name:'dbo.Code',defA:ALIAS('Code',20),defB:ALIAS('Code',10),reasonDb:'dbo.Customer.Code 使用這個 Type，要先處理後才能刪除並重建 Type',
   db:'-- 需手動處理：dbo.Customer.Code 使用這個 Type，要先處理後才能刪除並重建 Type\n-- 執行前要先處理：dbo.Customer.Code\n-- table 的欄位要先改成其他型別（computed column 要先移除），重建 Type 後再改回來\nDROP TYPE [Code];\n'+ALIAS('Code',20)},
  {id:302,name:'dbo.Phone',defA:ALIAS('Phone',30),defB:ALIAS('Phone',20),users:'dbo.P1、dbo.F1',
   db:'DROP PROCEDURE [P1];\nDROP FUNCTION [F1];\nDROP TYPE [Phone];\n'+ALIAS('Phone',30)+'\nCREATE FUNCTION dbo.F1(@p dbo.Phone) RETURNS int AS BEGIN RETURN LEN(@p) END\nCREATE PROCEDURE dbo.P1 @p dbo.Phone AS SELECT @p\nGRANT EXECUTE ON [P1] TO [AppUser];'}
].map(d=>({status:'ok',on:false,rk:'修改',kind:'修改',obj:'Type',item:'（定義）',av:'',bv:'',a:d.defA,b:d.defB,...d}));
// 目標是 YAML 時不知道哪些物件使用 Type：不標示需手動處理，只產生 DROP TYPE 與 CREATE TYPE
TYPE_DIFF.forEach(d=>Object.defineProperties(d,{hand:{get:()=>isDbSrc(srcOf('B'))?d.reasonDb:undefined},sql:{get:()=>isDbSrc(srcOf('B'))?d.db:`DROP TYPE [${bare(d.name)}];\n${d.defA}`}}));
const typeDemo=()=>location.hash==='#type';
function useDataset(){const want=oracleDemo()?ORACLE_DIFF:typeDemo()?TYPE_DIFF:targetEmpty()?emptyDiff():BASE_DIFF;if(DIFF===want)return false;DIFF=want;return true;}
let order=DIFF.filter(d=>d.on).map(d=>d.id);
function runCompare(keepSel){
  const a=srcOf('A'),b=srcOf('B');
  if(a.val===b.val){toast('基準與目標不能相同');return;}
  for(const [side,src] of [['A',a],['B',b]]){
    if(isDbSrc(src)&&badPw(srcConn(src),'pw'+side)){renderPw(side);toast('連線失敗：密碼錯誤');return;}
    if(isDbSrc(src)&&!takePw(srcConn(src),'pw'+side)){if(!keepSel){toast('請輸入 '+srcConn(src)+' 的密碼');return;}}
  }
  renderPw('A');renderPw('B');
  if(useDataset()&&!keepSel){order=[];DIFF.forEach(d=>d.on=false);}
  // 進入第二步時全部收合，只看得到物件類型
  if(!keepSel){OBJ_ORDER.forEach(o=>collapsed.add(o));opened.clear();}
  document.getElementById('emptyHint').style.display=targetEmpty()?'flex':'none';
    const n=k=>oneRow(DIFF.filter(d=>d.rk===k)).length;
  document.getElementById('stats').innerHTML=
    [['新增',n('新增'),'var(--green)'],['刪除',n('刪除'),'var(--red)'],['修改',n('修改'),'var(--yellow)'],['需手動處理',DIFF.filter(d=>isHand(d)||d.status==='delfile').length,''],['不支援／無法轉換',DIFF.filter(d=>blocked(d)&&d.status!=='delfile').length,'']]
    .map(s=>`<span class="st">${s[0]}<b style="color:${s[2]}">${s[1]}</b></span>`).join('<span class="sep">｜</span>');
  document.getElementById('resultPanel').style.display='none';
  setStep('c',2);renderDiff();
}
function visible(d){
  const q=document.getElementById('q').value.toLowerCase(),k=document.getElementById('fKind').value,o=document.getElementById('fObj').value;
  return (!k||d.rk===k)&&(!o||d.obj===o)&&(!q||(d.name+d.obj+d.item+d.av+d.bv+(d.defA||'')+(d.defB||'')).toLowerCase().includes(q));
}
const OBJ_ORDER=['Sequence','Type','Table','View','Procedure','Function','Package','Trigger'];
const collapsed=new Set(),opened=new Set();
let selKey=null;
const bare=n=>{const k=n.indexOf('.');return k<0?n:n.slice(k+1);};
const whole=d=>d.item.startsWith('（');
const catOf=d=>/^(IX|FT|UX)_/.test(d.item)?'Indexes':'Columns';
// 項目類型：畫面用 typeOf，SQL 檔名用 typeFile
const typeOf=d=>whole(d)?'—':catOf(d)==='Indexes'?'Index':'欄位';
const typeFile=d=>catOf(d)==='Indexes'?'Index':'Column';
// 子項的屬性表：[屬性, 基準, 目標]；只存在一邊時另一邊為「（不存在）」
const NA='（不存在）';
const PROPS={
  2:[['dbType','nvarchar(200)',NA],['type','string',NA],['Length','200',NA],['Unicode','是',NA],['Nullable','NULL',NA],['描述','客戶電子郵件',NA]],
  3:[['dbType','decimal(18,4)','decimal(18,2)'],['type','decimal','decimal'],['Precision','18','18'],['Scale','4','2'],['Nullable','NOT NULL','NOT NULL'],['描述','—','—']],
  6:[['dbType','timestamp','bytea'],['type','other','other'],['Nullable','NOT NULL','NOT NULL'],['描述','—','—']],
  9:[['Columns','(CustomerId)',NA],['Unique','否',NA]],
  10:[['dbType','nvarchar(150)','nvarchar(100)'],['type','string','string'],['Length','150','100'],['Unicode','是','是'],['Nullable','NOT NULL','NOT NULL'],['描述','客戶名稱','名稱']],
  11:[['dbType','tinyint',NA],['type','byte',NA],['Nullable','NOT NULL',NA],['描述','—',NA],['Default','0',NA]],
  13:[['Columns','(ProductName)',NA],['種類','FULLTEXT',NA]],
  14:[['Columns','(OrderDate DESC)','(OrderDate)'],['Unique','否','否']],
  18:[['Columns','(CustomerId)','(CustomerId)'],['Unique','否','否'],['INCLUDE','(OrderDate, Total)','(OrderDate)']],
  19:[['Columns','(Status)','(Status)'],['Unique','否','否'],['INCLUDE','(OrderDate, Total)','(Total, OrderDate)']],
  15:[['運算式','(Qty * Price * 1.05)','(Qty * Price)'],['描述','—','—']],
  16:[['描述','客戶編號','編號']],
  17:[['IDENTITY','(1,1)','無']]
};
function hintOf(d){
  if(d.rk!=='修改'&&d.defA!=null)return `定義 ${(d.defA||d.defB).split('\n').length} 行`;
  if(d.defA){const ops=lineOps(d.defA,d.defB);return `定義：${ops.filter(o=>o.t==='~').length} 行不同`;}
  if(whole(d)){const n=(d.rk==='刪除'?d.b:d.a).split('\n').filter(x=>x.trim()&&!x.startsWith('（')).length;
    return d.obj==='Table'?`整個 table（${n} 個欄位）`:`定義 ${n} 行`;}
  const p=PROPS[d.id];
  if(p&&d.rk==='修改')return p.filter(r=>r[1]!==r[2]).map(r=>`${r[0]}：${r[2]} → ${r[1]}`).join('；');
  return d.rk==='刪除'?d.bv:d.av;
}
function visible(d){
  const q=document.getElementById('q').value.toLowerCase(),k=document.getElementById('fKind').value,o=document.getElementById('fObj').value;
  return (!k||d.rk===k)&&(!o||d.obj===o)&&(!q||(d.name+d.obj+d.item+d.av+d.bv+hintOf(d)+(d.defA||'')+(d.defB||'')).toLowerCase().includes(q));
}
// 同一個欄位拆成多項差異（part）時，樹狀結構與明細合併成一列；收集清單仍各自一列
const colOf=d=>d.part?d.item.split('（')[0]:d.item;
const partOf=d=>d.item.split('（')[1].replace('）','');
const partsOf=d=>d.part?DIFF.filter(x=>x.part&&x.name===d.name&&colOf(x)===colOf(d)):[d];
const oneRow=list=>list.map(d=>partsOf(d)[0]).filter((d,i,a)=>a.indexOf(d)===i);
const rowHint=d=>partsOf(d).map(hintOf).join('；');
const isPartHand=d=>partsOf(d).some(isHand)&&!partsOf(d).every(isHand);
function box(items,attr){
  const pick=items.filter(d=>!blocked(d)),on=pick.filter(d=>d.on).length;
  return `<input type="checkbox" onclick="event.stopPropagation()" ${pick.length&&on===pick.length?'checked':''} ${pick.length?'':'disabled'} data-ind="${on>0&&on<pick.length?1:0}" onchange="${attr}">`;
}
const pad=n=>`style="padding-left:${10+n*18}px"`;
const pill=k=>`<span class="pill ${KIND_CLS[k]}">${k}</span>`;
const tag=d=>d.status==='delfile'?' <span class="pill modify">需手動處理</span>':d.status==='unsupported'?' <span class="pill delete" title="'+d.reason+'">不支援 DROP</span>':d.status==='manual'?' <span class="pill delete" title="'+d.reason+'">無法轉換</span>':isHand(d)?' <span class="pill modify" title="'+d.hand+'">需手動處理</span>':'';
function itemRow(d,depth,label){
  const k='I'+d.id,ps=partsOf(d),on=ps.filter(x=>x.on).length;
  return `<div class="trow ${blocked(d)?'disabled':''} ${selKey===k?'sel':''}" ${pad(depth)} onclick="pick('${k}')">
    <span class="caret none">▸</span><input type="checkbox" onclick="event.stopPropagation()" ${on===ps.length?'checked':''} data-ind="${on&&on<ps.length?1:0}" ${blocked(d)?`disabled title="${d.reason}"`:''} onchange="setItems([${ps.map(x=>x.id)}],this.checked)">
    <span class="nm">${label}</span>${pill(d.rk)}${isPartHand(d)?' <span class="pill modify">部分需手動處理</span>':tag(d)}<span class="hint2">${esc(rowHint(d))}</span></div>`;
}
function renderDiff(){
  const rows=DIFF.filter(visible),html=[];
  OBJ_ORDER.forEach(obj=>{
    const items=rows.filter(d=>d.obj===obj);
    if(!items.length)return;
    const names=[...new Set(items.map(d=>d.name))].sort((a,b)=>bare(a).localeCompare(bare(b)));
    const closed=collapsed.has(obj);
    html.push(`<div class="trow grp" ${pad(0)} onclick="toggleGroup('${obj}')"><span class="caret">${closed?'▸':'▾'}</span>${box(items,`setGroup('${obj}',this.checked)`)}${obj}<span class="cnt">${names.length} 個物件</span></div>`);
    if(closed)return;
    names.forEach(n=>{
      const its=items.filter(d=>d.name===n),key=obj+'|'+n;
      if(its.length===1&&whole(its[0])){html.push(itemRow(its[0],1,`<b>${bare(n)}</b>`));return;}
      const op=opened.has(key);
      html.push(`<div class="trow obj ${selKey==='O'+key?'sel':''}" ${pad(1)} onclick="pick('O${key}')"><span class="caret" onclick="event.stopPropagation();toggleObj('${key}')">${op?'▾':'▸'}</span>${box(its,`setObject('${n}',this.checked)`)}${bare(n)}<span class="cnt">${oneRow(its).length}</span>${pill(its[0].kind)}</div>`);
      if(!op)return;
      ['Columns','Indexes'].forEach(cat=>{
        const cs=its.filter(d=>catOf(d)===cat);if(!cs.length)return;
        const ck=key+'|'+cat,cc=collapsed.has(ck);
        html.push(`<div class="trow cat" ${pad(2)} onclick="toggleGroup('${ck}')"><span class="caret">${cc?'▸':'▾'}</span>${box(cs,`setItems([${cs.map(d=>d.id)}],this.checked)`)}${cat}<span class="cnt">${oneRow(cs).length}</span></div>`);
        if(!cc)oneRow(cs).forEach(d=>html.push(itemRow(d,3,colOf(d))));
      });
    });
  });
  document.getElementById('dtree').innerHTML=html.join('')||'<div class="dempty">沒有符合條件的差異</div>';
  document.querySelectorAll('#dtree input[data-ind="1"]').forEach(x=>x.indeterminate=true);
  renderDetail();updateCount();
}
function toggleGroup(k){collapsed.has(k)?collapsed.delete(k):collapsed.add(k);renderDiff();}
function toggleObj(k){opened.has(k)?opened.delete(k):opened.add(k);renderDiff();}
// 展開：只展開到物件，列出每個物件，物件底下的分類與子項不展開；收合：全部收合到物件類型
function expandAll(v){OBJ_ORDER.forEach(o=>v?collapsed.delete(o):collapsed.add(o));opened.clear();renderDiff();}
function pick(k){selKey=k;renderDiff();}
function setObject(n,v){DIFF.filter(d=>d.name===n&&visible(d)&&!blocked(d)&&d.on!==v).forEach(d=>setOn(d.id,v));renderDiff();}
function setItems(ids,v){DIFF.filter(d=>ids.includes(d.id)&&!blocked(d)&&d.on!==v).forEach(d=>setOn(d.id,v));renderDiff();}
function setGroup(obj,v){DIFF.filter(d=>d.obj===obj&&visible(d)&&!blocked(d)&&d.on!==v).forEach(d=>setOn(d.id,v));renderDiff();}
function setOn(id,v){DIFF.find(d=>d.id===id).on=v;order=order.filter(x=>x!==id);if(v)order.push(id);updateCount();}
function toggleVisible(v){DIFF.filter(visible).forEach(d=>{if(!blocked(d)&&d.on!==v)setOn(d.id,v);});renderDiff();}
function selected(){return order.map(id=>DIFF.find(d=>d.id===id));}
function updateCount(){const n=selected().length;document.getElementById('count').textContent=n;document.getElementById('toSql').disabled=!n;}
/* ---- 右側明細：比對頁與明細視窗共用 ---- */
const ACTION={'新增':'新增：基準有、目標沒有，勾選後會新增到目標。','刪除':'刪除：目標有、基準沒有。','修改':'修改：兩邊不同，勾選後會把目標修改成基準的樣子。'};
function detailOf(){
  if(!selKey)return null;
  if(selKey[0]==='O'){
    const [obj,name]=selKey.slice(1).split('|'),its=oneRow(DIFF.filter(d=>d.obj===obj&&d.name===name));
    if(!its.length)return null;
    return {title:`${obj}  ${bare(name)}`,desc:{t:`修改：${obj.toLowerCase()} 底下有 ${its.length} 項差異。勾選這個節點會勾選底下全部可勾選的項目。`},
      body:'<table class="ptable"><tr><th>類型</th><th>名稱</th><th>差異</th><th>說明</th></tr>'+
        its.map(d=>`<tr><td>${catOf(d)==='Indexes'?'Index':'Column'}</td><td>${colOf(d)}</td><td>${pill(d.rk)}</td><td class="mono">${esc(rowHint(d))}</td></tr>`).join('')+'</table>'};
  }
  const d=DIFF.find(x=>x.id===+selKey.slice(1));if(!d)return null;
  const title=whole(d)?`${d.obj}  ${bare(d.name)}`:`${catOf(d)==='Indexes'?'Index':'Column'}  ${colOf(d)}`;
  const byHand=partsOf(d).filter(isHand),byTool=partsOf(d).filter(x=>!isHand(x));
  const desc=blocked(d)?{t:d.reason,w:true}:isPartHand(d)?{t:`部分需手動處理：${byTool.map(partOf).join('、')}由工具執行；${byHand.map(x=>x.hand).join('、')}，勾選後可在第三步取得 SQL 或操作步驟。`,w:true}:isHand(d)?{t:`需手動處理：${d.hand}。工具不會執行，勾選後可在第三步取得 SQL 或操作步驟。`,w:true}:{t:ACTION[d.rk]};
  if(d.defA!=null){const [a,b]=defHtml(d.defA,d.defB,false);
    return {title,desc,defs:true,body:`<div class="panes"><div><div class="muted" style="font-size:calc(11px*var(--fs));margin-bottom:4px">基準</div><pre data-sync="1"><div class="lines">${a}</div></pre></div><div><div class="muted" style="font-size:calc(11px*var(--fs));margin-bottom:4px">目標</div><pre data-sync="1"><div class="lines">${b}</div></pre></div></div>`};}
  if(whole(d)){
    const base=d.rk!=='刪除',src=(base?d.a:d.b).split('\n').filter(x=>x.trim()&&!x.startsWith('（'));
    const cls=base?'ob':'ot';
    return {title,desc,body:'<table class="ptable"><tr><th>欄位</th><th>基準</th><th>目標</th></tr>'+
      (src.length?src.map(l=>{const [c,...t]=l.trim().split(/\s+/);return `<tr class="${cls}"><td>${c}</td><td class="mono">${base?t.join(' '):NA}</td><td class="mono">${base?NA:t.join(' ')}</td></tr>`;}).join(''):`<tr class="${cls}"><td colspan="3">${esc(d.a)}</td></tr>`)+'</table>'};
  }
  const p=partsOf(d).flatMap(x=>PROPS[x.id]||[['內容',x.av,x.bv]]);
  return {title,desc,body:'<table class="ptable"><tr><th>屬性</th><th>基準</th><th>目標</th></tr>'+
    p.map(r=>`<tr class="${r[2]===NA?'ob':r[1]===NA?'ot':r[1]!==r[2]?'d':''}"><td>${r[0]}</td><td class="mono">${esc(r[1])}</td><td class="mono">${esc(r[2])}</td></tr>`).join('')+'</table>'};
}
function detailHtml(x,withBtn){
  if(!x)return '<div class="dempty">選取左側的項目查看明細</div>';
  return `<div class="dhead"><div style="flex:1;min-width:0"><div class="t">${x.title}</div><div class="d ${x.desc.w?'warn':''}">${x.desc.t}</div></div>${withBtn?'<button class="btn btn-sm" onclick="openDetailWin()">在新視窗開啟</button>':''}</div>
    <div class="dbody ${x.defs?'defs':''}">${x.body}</div>`;
}
function bindSync(root){
  const ps=[...root.querySelectorAll('pre[data-sync]')];
  ps.forEach(el=>el.onscroll=()=>ps.forEach(o=>{if(o!==el&&(o.scrollTop!==el.scrollTop||o.scrollLeft!==el.scrollLeft)){o.scrollTop=el.scrollTop;o.scrollLeft=el.scrollLeft;}}));
}
function renderDetail(){
  const x=detailOf(),det=document.getElementById('ddet');
  det.innerHTML=detailHtml(x,true);bindSync(det);
  const w=document.getElementById('dwin');
  if(w.classList.contains('show')){document.getElementById('dwinTitle').textContent=x?`明細 — ${x.title}`:'明細';const wb=document.getElementById('dwinBody');wb.innerHTML=detailHtml(x,false);bindSync(wb);}
}
function openDetailWin(){document.getElementById('dwin').classList.add('show');renderDetail();}
function closeDetailWin(){document.getElementById('dwin')?.classList.remove('show');}
(function(){
  const sp=document.getElementById('dsplit'),tr=document.getElementById('dtree');
  sp.onmousedown=e=>{e.preventDefault();const x0=e.clientX,w0=tr.offsetWidth,max=tr.parentElement.offsetWidth-365;
    const mv=ev=>tr.style.width=Math.max(280,Math.min(max,w0+ev.clientX-x0))+'px';
    const up=()=>{removeEventListener('mousemove',mv);removeEventListener('mouseup',up);};
    addEventListener('mousemove',mv);addEventListener('mouseup',up);};
  const bar=document.getElementById('dwinBar'),win=document.getElementById('dwin');
  bar.onmousedown=e=>{if(e.target!==bar&&e.target.id!=='dwinTitle')return;e.preventDefault();const r=win.getBoundingClientRect(),dx=e.clientX-r.left,dy=e.clientY-r.top;
    const mv=ev=>{win.style.left=(ev.clientX-dx)+'px';win.style.top=Math.max(0,ev.clientY-dy)+'px';};
    const up=()=>{removeEventListener('mousemove',mv);removeEventListener('mouseup',up);};
    addEventListener('mousemove',mv);addEventListener('mouseup',up);};
})();
