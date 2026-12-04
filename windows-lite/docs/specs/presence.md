# 在線狀態（PS）

決策：**D-38（2026-12-04 使用者已確認；協定面待 Ben 審查）**：LINE 對照表 E1 的精簡版，做法和一般聊天軟體一樣：**在線顯示綠色，離線顯示灰色**，只有這兩種。依教室固定 IP 判斷「該位址有沒有 NekoChat 在回應」，**不做簽章身分證明**，**不改線上協定**（沿用已凍結的 NCMW-v2 `classroom.hello`），**不改 SQLite schema**。依據：D-04（教室 LAN／IP 歸戶）、D-28／D-29（E1 列入第 2a 批）、D-30（封鎖不外露）、F5（IP 只是標示，不代表身分）。

## 背景

- 2026-11-03 `9eae3d3` 完成簽章式在線探測；同日 `d9816d4` 依 D-04 改走教室 IP 流程後，簽章 hello 已無法驗證，產品模式的狀態因此改成固定的「在線狀態待確認」（`ChatWindow.Inbox.cs` `StateOf`）。
- 舊的簽章 `PresenceService` 只在封存的簽章 fixture 模式（`ArchivedIdentityFixture` 且有 wire 設定）才會建立；一般產品模式 `ChatRuntime.Presence` 為 `null`，`Presence?.Start()` 不做任何事，所以產品模式目前完全沒有在線偵測。即使送出 signed hello，教室節點也一律回 `unsupported_version`（`ClassroomEndpointAdapter.ValidateHead`），不能拿來用。
- beta.9 的發布說明寫著「在線狀態（Presence）啟動即探測」，但該版已包含上述隱藏。**目前沒有任何公開版本實際顯示過在線狀態。**

## 「在線」的意思：App 在背景開著，不等於對方看到

NekoChat 和一般聊天軟體一樣常駐背景：預設開機啟動（`Settings.AutoStartOnLogin = true`），關掉聊天視窗只是隱藏（`ChatWindow.OnClosing` → `Hide()`），收訊服務在 App 啟動時就開始，與聊天視窗無關；新訊息以桌面貓咪提醒（E2）。

| 使用者看到 | 意思 | 類比 |
|---|---|---|
| 🟢 在線 | 對方電腦上的 App 正在執行（前景或背景），現在傳會立刻收到 | 對方手機開著、有網路 |
| 已送出 | 對方 App 已把訊息存進自己的電腦並回確認；貓咪會跳提醒 | WhatsApp 灰色雙勾 |
| 已讀 | 對方聊天視窗在前景，且這則訊息真的顯示在畫面上（RR-06） | LINE「已讀」 |

- 在線、已送出都**不代表對方看到**；只有「已讀」才代表對方真的看到了。
- 對方關閉「傳送已讀回條」（D-28 可關）時，只會停在「已送出」，不會出現「已讀」。
- 對方從貓咪右鍵「離開」、關機或電腦睡眠時就是離線；訊息排隊，照原本的重試時程續送（PS-10）。

## 狀態定義：只有綠和灰

| 狀態 | 圓點 | 旁邊的小字 | 條件 |
|---|---|---|---|
| 在線 | `#237353` 綠色實心 | 在線 | 在線有效期內（PS-04）有一次成功；舊版 NekoChat 回應也算 |
| 離線 | `#8A96A7` 灰色實心（小字 `#596B80`） | 離線 | 其他所有情況：沒裝、沒開、關機、連不上、回應不是 NekoChat、App 剛啟動還沒確認 |

- 只用兩種顏色，不另外區分「沒安裝」「沒開 App」「最後在線時間」。灰色就是「現在傳不到」，原因不細分。
- 依 DESIGN.md 的 State Has Words Rule，圓點旁一律附「在線」／「離線」兩個字，不能只靠顏色（色弱使用者也看得懂）。
- 「未設定位址」、封鎖、移除與封存列沿用現有文字，不顯示圓點（PS-08）。

## 探測方式

**PS-01 以 `classroom.hello` 探測，不改協定**
- Given 名單內聯絡人 X 有有效位址
- When 進行一次在線探測
- Then 對 `POST http://X:8768/nekochat/classroom/v1/hello` 送出與傳送流程**位元組完全相同**的 `classroom.hello`（新 clientNonce），只看回應，不接著送 message
- And 回應經 `ClassroomResponseValidator`（HelloOk）驗證通過，或為精確的 legacy 400 body（舊版 NekoChat，同 `ClassroomSender` 判斷）時算**成功**；其他 HTTP 回應、連線拒絕、逾時、重設都算**失敗**
- And 不新增 frame、capability、HTTP 路徑或欄位；接收端不需要知道這是探測

**PS-02 每次探測有時限**
- Given 一次探測
- Then 連線加回應合計 2 秒逾時（沿用 `PresenceController.Deadline`）；逾時即取消，不重試同一次探測
- And 每個節點同時進行中的探測最多 4 個；超出的排隊，不併發轟炸

**PS-03 探測不影響傳送用的 session**
- Given 接收端 session 表限制為每來源 16 個、TTL 60 秒（`ClassroomSessionTable`）
- When X 以最高探測頻率（PS-06）探測 Y，同時 X 傳訊息給 Y
- Then X 的訊息照常送出；探測留下、未消耗的 session 每來源在 60 秒內不超過 5 個，不會擠掉傳送流程的 session
- And 探測端拿到 session 後直接丟棄，不 consume、不送 message

## 狀態判定

**PS-04 綠色維持多久**
- Given X 上一次成功（主動或被動）在時間 T
- Then 目前選取的對話在 T+45 秒內、其他列在 T+90 秒內維持綠色（沿用 `PresenceController` 的 TTL）
- When 超過有效期且最近一次探測失敗
- Then 轉為灰色
- And 單次失敗不會讓尚在有效期內的綠色提前變灰（避免教室 Wi-Fi 抖動造成閃爍）
- And App 剛啟動、還沒有任何結果時先顯示灰色；第一輪探測（PS-06）成功後幾秒內轉綠

**PS-05 對方找過我，就直接變綠**
- Given 本機收到來源 IP X 的合法 `classroom.hello`，或成功存入（含 duplicate）X 的 classroom／legacy 訊息，也就是現有 `OnCommunicationSucceeded(X)` 的觸發點
- Then 名單中位址為 X 的聯絡人視為一次成功、轉為綠色，並延後下一次主動探測（減少流量）
- And 這只證明 X 的 App 正在執行，不代表 X 看過我的訊息
- And 不新增觸發點：已讀回條等其他流量目前沒有呼叫 `OnCommunicationSucceeded`，本規格不擴大它的範圍
- And 來源以 accepted socket 的 IPv4 為準（D-04），不信任 body 裡自稱的位址
- And 實作訂閱現有的 `IChatStore.ClassroomCommunicationSucceeded` 事件（已讀回條的 RR-03 也用它），該事件已排除封鎖來源，所以來源已封鎖時不更新任何狀態（PS-08）

## 排程與負載

**PS-06 只探測看得到的人**
- Given 聊天視窗可見、未最小化、不在設定頁
- Then 只探測目前選取的對話，以及名單中實際可見的列（沿用 `UpdatePresenceView` 的可見範圍計算）
- And 選取中的對話每 15 秒一次，其他可見列每 30 秒一次，各加 ±20% 隨機抖動；連續失敗 3 次後改為 120 秒；第一次顯示時，非選取列在 0–10 秒間隨機錯開
- When 視窗隱藏、最小化或進入設定頁
- Then 停止排新的探測，進行中的探測讓它完成或逾時；狀態保留，但 PS-04 的逾時照算
- And 這只影響「我去看別人」；不論我的聊天視窗開不開，我的 App 都會在背景回應別人的探測，別人看到的我仍是綠色

**PS-07 全班負載上限**
- Given 36 台電腦都開著聊天視窗、名單都完整可見（最壞情況）
- Then 每台約每秒送 1.2 個 hello，每台約每秒接 1.2 個 hello；全班約每秒 42 個小型 HTTP 請求，每個控制 body ≤ 8 KiB
- And PS-05 會減少主動探測；這個數字是上限，用來估算教室 AP 負載，必須在【現場】驗收時實測

## 封鎖、移除與老師

**PS-08 封鎖與移除的列不探測**
- Given 聯絡人 X 已封鎖或已移除
- Then 不主動探測 X，也不因 X 的來訊更新狀態；名單沿用「已封鎖，歷史唯讀」／「已從名單移除…」文字，不顯示圓點
- And 本機仍照常回應 X 的 `classroom.hello`（D-30：不透露封鎖）

**PS-09 老師與自動聯絡人同規則**
- Given 老師（置頂）或 `source='auto'` 的聯絡人
- Then 探測與綠／灰規則完全相同；在線狀態不授予任何身分或權限（CT-03、F5）

## 與傳送的關係

**PS-10 變綠不改變待送時程（beta.17）**
- Given X 從灰色轉為綠色（主動或被動）
- Then outbox 待送項目與已讀回條沿用原本的重試時程（與 beta.16 相同），在線狀態不提早觸發重送
- And **不會**自動重送 `unconfirmed` 的嘗試；那些仍需使用者手動按重送（沿用現行規則）
- 備註：「變綠時提早續送」延後到之後的版本；需要在 claim 的同一個交易內判斷聯絡人仍有效，避免移除或改 IP 時提早失敗

**PS-11 綠／灰不改變送出結果**
- Given 任何在線狀態
- Then 「已送出」「尚未確認送達…」「等待傳送…」等文字只由 ACK／傳送結果決定；綠色不代表訊息已送達，灰色也不阻止使用者送出
- When 對象為灰色時按傳送
- Then 照現行 outbox 規則排隊，不跳確認視窗

## 介面

**PS-12 名單與標頭顯示** 【WPF】
- Given 產品（教室）模式
- Then 名單列頭貼旁與對話標頭顯示綠色或灰色圓點，旁邊附「在線」／「離線」
- And 取代目前固定的「在線狀態待確認」；`LegacyUnread > 0` 時在前面加「舊版訊息・」的現行規則保留
- And 封存的簽章 fixture 模式（`ArchivedIdentityFixture`）保持原樣，不使用本規格

**PS-13 隱私說明** 【WPF】
- Given 設定頁的隱私區
- Then 顯示一句固定說明：「只要 NekoChat 開著，名單上的人就能看到你在線。」
- And 本版不提供「隱藏在線」：hello 是收訊的必要步驟，關掉在線顯示也擋不住別人探測，提供開關會造成錯誤的安全感（Q1 已決定不做）

## 舊路徑清理

**PS-14 產品模式不建立簽章探測**
- Given 產品（教室）模式
- Then 維持現況，不建立舊的簽章 `PresenceService`；在線狀態只由本規格的教室探測提供
- And `ArchivedIdentityFixture` 模式與 `ARCHIVED-SUPERSEDED.md` 列出的 `PresenceChecks`／`PresenceWireChecks` 維持不變，不刪任何既有斷言或凍結向量

## 診斷

**PS-15 探測不灌爆診斷日誌**
- Given 探測成功或失敗
- Then 不逐筆寫入 `DiagnosticJournal`；只累計分類次數（success、legacy、foreign、refused、timeout、reset），不含 IP、不含名稱
- And 這些分類只供排查問題，不顯示在名單上（名單只有綠／灰）

## 使用者決定（2026-12-04 照建議採用）

| # | 問題 | 決定 | 理由 |
|---|---|---|---|
| Q1 | 要不要提供「隱藏在線」 | 不做 | 對方仍可用 hello 探測；只能做到「我不看別人」，做不到「別人看不到我」 |
| Q2 | 聊天視窗關著時，桌面貓咪要不要顯示老師在線 | 不做 | 視窗關著時不探測，降低全班背景流量 |
| Q3 | 是否等 A4 對外名稱／A5 頭貼／B18 輸入中一起做 | 在線狀態先做，不等 | 本規格不改協定，可以獨立上線；那三項需要 `profile.v1` 另寫協定規格 |

## 測試對應

依 [README](README.md) 的規則，每條規格對應 NekoChat.Tests 中以規格編號開頭的 scenario。

- **Core loopback 多節點**：PS-01～PS-11、PS-14、PS-15。必測負面情境：非 NekoChat 的 HTTP 回應不得變綠；逾時後不得殘留探測；封鎖來源不更新狀態；PS-03 在最高頻率下傳送仍成功；PS-10 變綠不提早重送；PS-11 狀態不改變送出文字。
- **【WPF】**：PS-12、PS-13，以及 PS-06 的可見範圍與視窗隱藏停止探測。
- **【現場】**（兩台以上實體 Windows／教室網路，不得以 loopback 代替）：
  - 對方關 App → 選取中最慢約 60 秒、其他列最慢約 2 分鐘內變灰
  - 對方開 App → 下一輪探測內變綠；待送照原本時程續送（PS-10）
  - 對方只關聊天視窗、貓咪還在 → 仍是綠色
  - 全班同時開啟時的 AP 負載，與 PS-07 的上限比對

## 交付時要一起處理

- 發布說明寫明「在線狀態首次實際顯示」，並更正 beta.9 說明中「在線狀態啟動即探測」的不實描述。
- [LINE-PARITY.md](LINE-PARITY.md) 的 E1 在實作合併後才改成 ✅；規格階段只連到本文件。
