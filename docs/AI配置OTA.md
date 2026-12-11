# AI 配置 OTA（不重新打包就能更新提示词/知识/规则）

对应代码：`Services/AiConfig.cs`（拉取/校验/落盘/日志）、`Services/AiKnowledge.cs`（提供内置默认）、
`Pages/AiPage.cs`（右上角「⟳ 更新 AI 配置」）、`App.cs`（启动后台拉一次）。

## 1. 远端地址

- 默认：`https://raw.githubusercontent.com/xiaobosjds/qfdl/main/ai.json`
- 覆盖：`XY\AI更新.ini`

```ini
; 自定义 AI 配置地址
Url=https://raw.githubusercontent.com/xiaobosjds/qfdl/main/ai.json
```

`Url=` 也认 `地址=` / `配置地址=`；还可以写 `file:///…/ai.json` 或本地路径（台架/内网自测用）。

## 2. 配置结构

```json
{
  "version": 3,
  "systemPrompt": "……系统提示词……",
  "grabPrompt": "……AI 抓数据的提示词……",
  "keywords": ["数据中心", "定位", "同位"],
  "ops": ["latest", "query"],
  "updated": "2026-12-11"
}
```

| 字段 | 作用 | 缺省 |
| --- | --- | --- |
| `version` | 版本号，**必须 ≥1**；比本地大才覆盖 | 缺了整份丢弃 |
| `systemPrompt` | AI 页发请求的系统提示词 | 用内置（1184 字） |
| `grabPrompt` | 「📥 AI 抓数据」让模型写规则的提示词 | 用内置 |
| `keywords` | 关键词表（判断问题是否本领域、无 Key 兜底提示用） | 用内置 7 个 |
| `ops` | `<<RUN>>` op 白名单 | `latest` / `query` |
| `updated` | 配置日期，只用于排查 | 可缺 |

安全上限：单个 prompt **≤ 20000 字**，超了整份丢弃；根必须对象、`version` 必须正整数。

## 3. 加载优先级

1. `XY\AI配置.json`（已下载的那份，文件被外部改过会按时间戳自动重读）；
2. 内置 `AiKnowledge`（`BuiltinPrompt()` / `BuiltinGrabPrompt` / `BuiltinKeywords` / `BuiltinOps`）。

即：**有配置用配置，没配置（或配置非法）用内置**，AI 任何时候都能答。

## 4. 更新流程（静默）

启动 → `AiConfig.StartBackgroundPull()` 后台拉一次（12 秒超时）→ 解析校验 → 版本比本地新才写
→ 原子替换（先写 `AI配置.json.tmp` 再 `File.Replace`/`Move`）→ 记一行日志。

任何失败（断网、超时、非法 JSON、超长、写盘失败）都**保留旧配置**、只写日志、不弹窗、不挡启动。

`XY\AI配置.log` 一行一次更新（制表符分隔）：

```
2026-12-11 19:24:23	版本 3	已更新（v1 → v3）	19ms
2026-12-11 19:24:23	版本 2	已是最新（v3）	0ms
2026-12-11 19:24:23	版本 ?	失败：非法 JSON：…	5ms
```

## 5. 手动刷新

AI 页右上角「⟳ 更新 AI 配置」：点一下立刻拉一次，提示只有三种 ——
`已更新到 v3` / `已是最新（v3）` / `失败：…`（失败时旧配置原样保留）。

## 6. 发版怎么发

把上面的 `ai.json` 推到 `qfdl` 仓库的 `main` 分支（`version` 加 1）即可，用户端不用重新安装。
本地验收/回归：`_fan\work\aiota`（台架，本地假 URL，`dotnet run`）。

## 7. 验收结果（台架实测）

| 场景 | 结果 |
| --- | --- |
| 本地假 URL 放 v3 → 启动 | `XY\AI配置.json` 生成，`AI配置.log` 一行「已更新（v1 → v3）」 |
| version 改回 2 | 不覆盖，日志「已是最新（v3）」 |
| 非法 JSON / 断网 | 保留 v3，日志「失败」；删掉配置 + 断网 → 走内置 1184 字兜底，op/本地知识照常能答 |
| prompt 20001 字 / 缺 version / 根是数组 | 三种都被拒，v3 不变 |
| 真 HTTP（127.0.0.1）+ `StartBackgroundPull` | v7、v8 都能拉进来并立即生效 |
| 手动按钮三种提示 | 已更新到 v3 / 已是最新（v3）/ 失败：… 各一次 |
