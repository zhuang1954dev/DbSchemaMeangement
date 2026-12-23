# 專案與連線

- 涉及模組：Application, Infrastructure.Files, Infrastructure.SqlServer, Infrastructure.Oracle, Infrastructure.Git, App
- 原型：[connections.html](../prototype/connections.html)、[project-settings.html](../prototype/project-settings.html)

## 規格

### 入口

- 側邊欄專案卡片的「切換專案」：下拉選單列出所有專案（目前專案前有 ✓），最後一項是「＋ 新增專案」。側邊欄收合時，按專案圖示開啟同一個選單。
- 側邊欄「資料庫連線」：連線清單與新增／編輯表單。
- 側邊欄「專案設定」：專案名稱、YAML 資料夾、刪除專案、基準版 YAML、Git。

### 行為

- 可以建立多個專案並切換；一個專案包含名稱、YAML 資料夾位置、連線設定清單。
- 新增專案要輸入專案名稱（必填）與 YAML 資料夾；建立後自動切換到新專案並回到首頁。
- 「新增專案」視窗與專案設定頁的 YAML 資料夾欄位旁有「瀏覽…」，開啟系統的資料夾選擇視窗，選好的路徑填入欄位。欄位已有路徑且資料夾存在時，選擇視窗從該資料夾開啟；欄位空白或資料夾不存在時，從系統預設位置開啟。欄位也可以直接輸入路徑。

#### 情境：YAML 資料夾不存在
- 前提：YAML 資料夾欄位填了一個不存在的路徑，例如 `D:\Projects\ERP\Schema`，而 `D:\Projects\ERP` 也不存在。
- 操作：在「新增專案」按「建立」，或在專案設定頁按「儲存設定」。
- 結果：
  - 自動建立該資料夾與缺少的上層資料夾，然後建立／儲存專案。
  - 無法建立時（例如沒有權限），顯示「無法建立 YAML 資料夾：<錯誤訊息>」，不建立／不儲存專案，「新增專案」視窗保持開啟。
  - YAML 資料夾留白時不建立資料夾，專案照常建立／儲存。
- 切換專案後停留在原本的頁面，內容換成新專案的資料。
- 連線設定包含：連線名稱（必填）、資料庫類型、主機、Port、資料庫、帳號。Port 空白時使用各資料庫的預設 port。
- 表單的欄位名稱依資料庫類型顯示該資料庫慣用的名稱；連線清單的欄位標題固定為「名稱｜資料庫｜Host｜Database」：

  | 資料庫類型 | 主機 | Port | 資料庫 | 帳號 |
  |---|---|---|---|---|
  | SQL Server | Server | Port | Database | Login |
  | MySQL / MariaDB | Host | Port | Database | User |
  | PostgreSQL | Host | Port | Database | Username |
  | Oracle | Host | Port | Service Name 或 SID | Username |

- 資料庫類型為 Oracle 時，多一個「連線方式」選項：Service Name（預設）或 SID，第三個欄位的名稱跟著顯示「Service Name」或「SID」。切換成其他資料庫類型時不顯示，也不儲存這個選項。
- 資料庫類型為 SQL Server 時，多一個「信任伺服器憑證」勾選框，預設不勾選；勾選後連線時不驗證伺服器憑證（用於自簽憑證的 SQL Server）。切換成其他資料庫類型時不顯示，也不儲存這個選項。
- 每次開啟工具都不選專案，專案卡片與上方列顯示「尚未選擇專案」；由使用者按「切換專案」選擇，選擇的專案只在工具開著期間有效。
- 專案清單、連線設定、側邊欄收合狀態、文字大小存在使用者電腦的設定檔（Windows 為 `%APPDATA%\DbSchemaManager\settings.json`），不寫進 YAML 資料夾。
- 連線設定沒有密碼欄位，設定檔內不存密碼。
- YAML 資料夾還沒有 schema 時，專案設定頁顯示「基準版 YAML」區塊：「YAML 資料夾還沒有 schema。」與「從資料庫建立基準版 YAML」；已經有 schema 時不顯示這個區塊。
- 專案設定頁「Git」區塊的「Git Repository」顯示自動偵測的結果（依已儲存的 YAML 資料夾）：在 repo 內為「<repo 根目錄>（YAML：<相對路徑>）」，例如「D:\Projects\ERP\Schema（YAML：.）」；不在 repo 內為「YAML 資料夾不在 git repo 內」。
- 「git init 並 commit」只在 YAML 資料夾不在 git repo 內時顯示；YAML 資料夾還沒有 schema 時停用，旁邊說明「YAML 資料夾還沒有 schema，請先建立基準版 YAML」。
- 比對來源可從目前專案的連線、YAML 資料夾中挑選，也可臨時指定連線或任意 YAML 資料夾；臨時指定的連線不存進專案。細節見 [schema-compare.md](schema-compare.md)。

#### 情境：開啟 YAML 資料夾
- 前提：在專案設定頁，YAML 資料夾欄位填了路徑，例如 `D:\Projects\ERP\Schema`。欄位留白時「開啟資料夾」不能按。
- 操作：按「瀏覽…」旁的「開啟資料夾」。
- 結果：
  - 用系統的檔案總管開啟欄位中的路徑，不必先儲存設定。
  - 資料夾不存在時顯示「YAML 資料夾不存在：<路徑>」，不建立資料夾。
  - 系統無法開啟時顯示「無法開啟資料夾：<路徑>」。

#### 情境：刪除專案
- 前提：在專案設定頁。
- 操作：按「刪除專案」並在確認視窗按「確定」。
- 結果：專案從清單移除，回到首頁並切換到剩下的第一個專案；沒有其他專案時顯示「尚未選擇專案」。YAML 資料夾內的檔案不會被刪除。按「取消」則不刪除。

#### 情境：從資料庫建立基準版 YAML
- 前提：專案 YAML 資料夾還沒有 schema。
- 操作：在專案設定頁按「從資料庫建立基準版 YAML」，選專案的資料庫連線（例如「ERP Production · SQL Server」），輸入密碼，按「建立」。工具開啟後已經輸入過這個連線的密碼時，顯示「✓ 已輸入 <連線> 的密碼（工具開著期間記住）」，不必再輸入；按「重新輸入」可以改密碼。
- 結果：讀取資料庫結構，存到專案 YAML 資料夾，關閉視窗，「基準版 YAML」區塊消失，「git init 並 commit」可以使用。

#### 情境：建立基準版 YAML 失敗
- 前提：連線失敗，或選的連線是還不能讀取 schema 的資料庫（MySQL/MariaDB、PostgreSQL）。
- 操作：按「建立」。
- 結果：視窗不關閉，在「建立」上方顯示錯誤訊息，例如「尚未支援讀取這種資料庫的 schema」；YAML 資料夾不寫入任何檔案。連線失敗或密碼錯誤時，密碼欄保留剛才使用的密碼，不顯示「✓ 已輸入」。

#### 情境：git init 並 commit
- 前提：YAML 資料夾不在 git repo 內，且已經有 schema。
- 操作：按「git init 並 commit」，在視窗確認 Commit Message（多行輸入框，按 Enter 換行、不會送出；預設高度 3 行，隨輸入內容增高，視窗到達螢幕高度後改在框內捲動；預設「建立 schema YAML」，留白時不能送出），按「git init 並 commit」。
- 結果：在 YAML 資料夾執行 `git init`，commit 資料夾內所有檔案，Git Repository 改為 YAML 資料夾，例如「D:\Projects\ERP\Schema（YAML：.）」，按鈕消失。執行失敗時（例如電腦沒有安裝 git）視窗不關閉，顯示錯誤訊息。

#### 情境：刪除連線
- 前提：在資料庫連線頁。
- 操作：按該列的「刪除」並在確認視窗按「確定」。
- 結果：連線從清單移除，記住的密碼一併清除。

#### 情境：測試連線時輸入密碼
- 前提：在資料庫連線頁填好連線，資料庫類型為 SQL Server 或 Oracle。
- 操作：按「測試連線」。
- 結果：
  - 工具開啟後第一次使用這個連線時，跳出視窗要求輸入密碼；按「取消」則不測試。
  - 連線成功時顯示「連線成功」並記住密碼，之後再測試不再詢問，直到關閉工具。
  - 連線失敗時顯示「連線失敗：<錯誤訊息>」，不記住密碼，下次測試跳出的密碼視窗帶入上次輸入的內容。

### 限制

- 資料夾已經有 schema 時，不提供「從資料庫建立基準版 YAML」。
- 測試連線目前只支援 SQL Server 與 Oracle；MySQL/MariaDB、PostgreSQL 按「測試連線」時顯示「尚未支援 <資料庫類型> 的測試連線」。
- 專案名稱、連線名稱不可空白；Port 必須是 1～65535 的數字。
