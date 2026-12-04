# NekoChat Lite v0.1.0-beta.17 — 聯絡人在線狀態

**[下載 Windows 安裝檔（建議）](https://github.com/yuipan0611/whats-up-my-neighbor-ai-input-windows/releases/download/nekochat-lite-v0.1.0-beta.17/NekoChat-Setup-win-x64.exe)** · [免安裝版](https://github.com/yuipan0611/whats-up-my-neighbor-ai-input-windows/releases/download/nekochat-lite-v0.1.0-beta.17/NekoChat-Lite.exe)

- 名單上的聯絡人會顯示在線狀態：對方電腦開著 NekoChat 時顯示綠點「在線」，否則顯示灰點「離線」。對話標頭也會顯示同樣的狀態。
- 只在聊天視窗開著時確認在線狀態：目前對話約每 15 秒、畫面上看得到的同學約每 30 秒；視窗縮小或關閉時不確認。收到對方訊息時會直接變綠。
- 對方從離線變成在線時，等待重送的訊息會提早再試一次；送出失敗、需要手動重送的訊息不會自動重送。
- 已封鎖或已移除的聯絡人不顯示圓點，也不會被確認在線狀態。
- 在線狀態依 IP 判斷「這台電腦有 NekoChat 在回應」，不代表身分驗證。只要 NekoChat 開著，名單上的人就能看到你在線（設定頁有說明）。
- 在線狀態若發生非預期錯誤，會自動停用並全部顯示灰點，不影響收發訊息。
- `beta.15` 起已啟用自動更新者會沿用背景更新；也可從貓咪選單「檢查更新…」手動更新。升級保留本機設定與聊天資料。

這是未簽署的 Windows x64 預發布測試版。在線狀態使用既有的教室連線，不需要新的防火牆設定；多台教室電腦同時使用的負載仍待現場驗收。
