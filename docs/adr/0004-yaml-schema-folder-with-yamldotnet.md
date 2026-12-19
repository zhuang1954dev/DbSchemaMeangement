# 0004 以 YamlDotNet 讀寫 schema YAML 資料夾，一個物件一個檔案

- 狀態：已採用
- 日期：2026-12-19
- 相關：#3、#8、#9

## 背景

schema 要存成 YAML，可選用 git 保存異動紀錄（[CLAUDE.md](../../CLAUDE.md)）。#9 需要在 `Infrastructure.Files` 讀寫 schema 與 YAML 資料夾，因此要加入 YAML 套件並決定檔案結構。

## 選項

- 套件：YamlDotNet。未記錄其他選項。
- 結構：`database.yaml` 加上 `tables/`、`views/`、`procedures/`、`functions/`、`triggers/`、`types/`，每個物件一個檔案（#9）。未記錄其他選項。

## 決定

`Infrastructure.Files` 以 `PackageReference` 引用 YamlDotNet 讀寫 YAML；資料夾結構與欄位定義在 [schema-file.md](../specs/schema-file.md)。

## 後果

- 只有 `Infrastructure.Files` 引用 YamlDotNet，Domain 與 Application 不受影響。
- 程式物件的定義用 `|` 區塊保存；含 `\r` 時改用雙引號格式，以保留原本的換行。
