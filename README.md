# 团子 · Mochi Desktop Pet

面向 Windows 10/11 的轻量级 AI 桌面宠物。基于原生 .NET Framework 4.8 与 WPF 构建，无 Electron、无常驻浏览器内核、无需安装 Python 或 Node 运行时，常驻内存约 55–65 MiB。

## 下载与更新入口

- **最新版本下载 / 更新页**：[点击打开 GitHub Releases 最新版](https://github.com/xingtongl5-cyber/mochi-pet/releases/latest)
- **全部历史版本**：[查看所有 Releases](https://github.com/xingtongl5-cyber/mochi-pet/releases)
- **软件内一键直接更新（已默认绑定本仓库，免配置）**：
  1. 右键桌宠打开「团子小屋」，点击左侧栏底部 **「检查更新 v0.5.0」**；或进入 **「偏好设置 → 应用更新」** 点击 **「检查并更新」**。
  2. 软件自动请求 GitHub Releases API 对比版本号，发现新版后展示更新说明。
  3. 点击确认即可自动下载 `Mochi-Windows.zip`、校验并原地替换程序（失败自动回滚 `Mochi.exe.old`），随后自动重启进入新版本。
  4. 也可直接点击 **「打开发布页」** 在浏览器查看完整更新日志。

## 核心功能

| 模块 | 能力说明 |
| --- | --- |
| 原生桌宠与 8 段动作 | 内置 8 段 24 fps 透明动作包（待机、挥手、思考、收信、欢呼、吃小鱼、打盹、小跑），支持自定义 `.mochipack` / `.mochi` 视频或精灵图导入，提供「动作预览」与「恢复团子」。 |
| 多角色库与头饰换装 | 借鉴 VPet 开放角色目录结构：内置团子/柚子/空空 3 位独立人设与台词角色，支持 5 款头饰挂件自由搭配；支持新建自定义角色（独立目录 `characters/<id>/character.json` + 动作/精灵图，不再互相覆盖）及 `.zip` 角色包一键导入导出。 |
| 桌面高频互动与物理 | 借鉴 VPet 与 Shimeji：鼠标头顶轻扫「摸头杀」与飘心粒子、分部位触摸、悬停 6 键快捷条、拖到其他窗口标题栏上方稳稳坐上去（窗口移动跟随、关闭自动落回）、拖高松手重力回落、贴边偷看、任务栏自主散步、WASAPI 听歌自动律动跳舞、零钩子工作陪伴打气与一键鼠标穿透。 |
| 亲密度与轻度养成 | Lv.1–Lv.20 成长称号体系、心情/饱腹/小鱼干小卖部（鲷鱼烧/热牛奶/猫薄荷）、每日签到奖励与可选「纯陪伴无负担模式」。 |
| Sequoia 磨砂设置面板 | 720 x 500 独立设备像素布局，支持跟随系统 / 浅色 / 深色主题与 Windows 合成器磨砂效果；系统关闭透明效果或不支持时自动降级为不透明实色界面。 |
| AI 自主操控电脑（参考 Kalino） | 参考开源项目 [anycua/kalino](https://github.com/anycua/kalino)（Apache-2.0）原生移植到 `.NET 4.8`：支持 `shell:AppsFolder` 开始菜单全量应用索引、`DWMWA_CLOAKED` 窗口枚举与 `AttachThreadInput` 可靠置顶、后台线程 UI Automation 控件树读取、`SendInput` 逻辑坐标键鼠与 `KEYEVENTF_UNICODE` 中文输入、UAC 安全桌面与 UIPI 管理员权限预检、三层敏感安全闸门（发送/删除/支付与危险命令强制二次确认 + 计算器数字键盘删除豁免），以及视觉/纯控件多步规划循环（按 `Esc` 随时急停）。 |
| AI 对话与定时提醒 | 兼容 OpenAI Chat Completions 接口，支持多轮上下文、聊天内零 Token 快捷连招（「打开微信 / 切换到浏览器 / 按下ctrl+c / 输入文字」）、自定义本地应用/文件夹快捷指令与定时/专注提醒。 |
| 语音输入与朗读 | 支持本机 Kalino（QVoice WebSocket）语音、Windows 中文离线语音识别、系统听写（Win+H）及中文语音朗读回复。 |
| 免服务器一键加好友 | 跨网默认走开源公共中继 `https://ntfy.sh` + 本地端到端 ECDH/AES-256 加密，只需发 8 位邀请码（如 `MOCHI-XXXX-XXXX`）3 秒自动互加，支持「戳一戳」与送小鱼；局域网默认免配置自动发现（亦支持自建中继或私密房间码）。 |
| 应用内在线更新 | 原生 .NET 接入 GitHub Releases（含共享 IP 触发 API 限流时的 `github.com/releases/latest` 免限流兜底），一键检查、下载、替换并自动重启。 |

## 快速开始

1. 从 [GitHub Releases](https://github.com/xingtongl5-cyber/mochi-pet/releases/latest) 下载 `Mochi-Windows.zip` 并完整解压到固定目录。
2. 确保 `Mochi.exe` 与 `Mochi.mochipack` 位于同一文件夹，双击运行 `Mochi.exe`。
3. 常用操作：
   - **鼠标在头顶来回轻扫**：触发「摸头杀」（飘爱心粒子、提升亲密度与心情、赚小鱼干）
   - **单击不同部位**：摸头 / 捏脸蛋 / 戳肚肚 / 轻拉尾巴触发不同反馈
   - **悬停桌宠**：浮出快捷互动条（摸头、喂食、聊天、好友、穿透、小屋）
   - **拖动桌宠**：拖到高处松手轻柔重力落回任务栏；拖到屏幕左右边缘半身贴边偷看
   - **双击团子**：打开 AI 聊天窗口
   - **右键团子**：打开团子小屋
   - **托盘图标**：隐藏或开启鼠标穿透后，单击托盘图标立即恢复

更详细的使用、动画制作、语音与自建中继说明见 [docs/WINDOWS.md](docs/WINDOWS.md)。

## 后续版本发布流程

客户端已默认绑定 `xingtongl5-cyber/mochi-pet`，点击「检查更新」时会自动拉取最新 Release 下的 `Mochi-Windows.zip`：

1. 修改 [win/Update.cs](win/Update.cs) 中的 `AppVersion`（如升级为 `"0.3.0"`）。
2. 运行 `bash build.sh test && uv run test.py && python muse_kit.py` 生成新的 `dist/Mochi-Windows.zip`。
3. 提交代码并推送，然后发布新 Release（附加 `dist/Mochi-Windows.zip`）：

```bash
git add -A
git commit -m "release: v0.3.0"
git push origin main
gh release create v0.3.0 dist/Mochi-Windows.zip --title "v0.3.0" --notes "本次更新说明"
```

4. 旧版本用户点击软件内 **「检查更新」** 即可自动检测、下载并重启升级到最新版。

## 开发、构建与验证

构建环境需要 Windows 10/11 x64、系统自带 .NET Framework 4.8（`csc.exe`）与 `WinMetadata`。测试依赖 `uv` 与 Node 22+。

```bash
# 编译主程序与测试工具
bash build.sh test

# 运行全量自动化测试（AI、语音网关、ECDH、中继、组播、更新器、UI 交互与句柄泄漏检测）
uv run test.py

# 校验 8 段动画槽与帧率
uv run test_pack.py
./dist/Playback.exe dist/Mochi.mochipack

# 测量常驻内存与 CPU 占用
python measure.py

# 打包 Windows 发布包（dist/Mochi-Windows.zip）与 Muse 提示词包（dist/Mochi-Muse.zip）
python muse_kit.py
```

如需从原始 8 段 Muse 绿幕视频重建 `dist/Mochi.mochipack` 并导出 23 秒预览：

```bash
uv run prepare_muse.py dist/muse_raw
./dist/Playback.exe dist/Mochi.mochipack --export
uv run preview_muse.py
```

## 文档导航

- [完整开发计划与主流桌宠功能对标](docs/ROADMAP.md) — 亲密度养成、多角色更换、桌面物理互动、AI 进阶与社交串门规划
- [Windows 使用与动画制作指南](docs/WINDOWS.md) — 动画转换、语音服务、壁纸互动、好友中继部署
- [技术调研记录](docs/RESEARCH.md) — 参考实现与内存预算边界
