# 复用项目与技术调研

## Windows 实现复核

下文的 Tauri 方案是原型时期的规划。首版改用系统自带的 WPF、WIC、DPAPI、CNG 和 System.Speech。固定成本主要是 CLR 与窗口合成。适用于 Windows 优先的单进程原型。后续跨平台仍需另做适配。

| 实际查看的实现 | 采用的部分与边界 |
| --- | --- |
| [dsh-pet 动画控制](https://github.com/ysyyhhh/dsh-pet/blob/a17346b/src/renderer/AnimationController.ts) 和 [精灵图约定](https://github.com/ysyyhhh/dsh-pet/blob/a17346b/src/renderer/codex-pet/PetContract.ts) | 每行一个状态，按帧时长播放，临时动作后恢复。使用单调时钟换算当前帧。未接入在线宠物商店。 |
| [dsh-claude-pet 0.6.0](https://www.npmjs.com/package/dsh-claude-pet/v/0.6.0) | 查看发布包实图与 pet.css，不规则眨眼、状态对应道具、设置预览。角色另行创作。 |
| [VPet PNGAnimation](https://github.com/LorisYounger/VPet/blob/main/VPet-Simulator.Core/Graph/PNGAnimation.cs) | 帧缓存、循环与播放时长分离。默认皮肤分层绘制，兼容图集走缓存切片，视频离线转换后播放。 |
| [Kalino 语音网关](https://github.com/anycua/kalino/blob/012ec2ee38f63e69e7390d4b08a83942d16ff35a/crates/voice/src/gateway.rs) 与 [动作执行器](https://github.com/anycua/kalino/blob/012ec2ee38f63e69e7390d4b08a83942d16ff35a/crates/agent/src/agent.rs) | 接入本机 WebSocket、单声道 16 kHz PCM、partial 与 final，执行前预览，检查窗口变更，允许取消。未复制其常开麦克风和全桌面自由操作。 |
| [LocalSend 协议](https://github.com/localsend/protocol) | 参考局域网组播发现。消息结构、密钥和中继独立，不与 LocalSend 或 Muse 互通。 |
| [DesktopPet](https://github.com/kami1457/DesktopPet) 与 [PetForDesktop](https://github.com/Renardjojo/PetForDesktop) | 阅读项目说明中关于亲密度、喂食、动作和外观设置的设计。未复用素材。 |

调研日期：2026-12-26

## 可复用项目

| 项目 | 许可证 | 技术 | 适合复用的部分 | 结论 |
| --- | --- | --- | --- | --- |
| [KuroCat](https://github.com/qianyiai/KuroCat) | MIT | Tauri 2、TypeScript、Three.js | 透明桌宠窗口、动画资源组织、Tauri 工程结构 | 首选参考。优先复用可独立抽出的 MIT 代码或资源，并保留许可证声明 |
| [desktop-pet-assistant-template](https://github.com/wpq250dollars/desktop-pet-assistant-template) | MIT | Electron、React、Supabase | 远程消息、收件箱、设置中心、移动端发送页的产品结构 | 借鉴消息模型和设置页，不采用 Electron 作为最终底座 |
| [Capri](https://github.com/PatchSenator/capri-ai-desktop) | 未声明清晰的 SPDX 许可 | Python | AI 桌宠、屏幕任务、游戏叠加层的功能方向 | 只研究功能，不复制代码或资源，直到许可明确 |
| [cc-haha](https://github.com/NanmiCoder/cc-haha) | 仓库标记为 NOASSERTION | Electron/多端 | Computer Use、远程访问、任务型桌宠的产品思路 | 只研究架构和安全边界，不直接合并代码 |
| [Clawd on Desk](https://github.com/rullerzhou-afk/clawd-on-desk) | AGPL-3.0 | Electron | 桌宠状态机、Agent 事件驱动、托盘体验 | 不作为本项目底座。若未来链接或改动其代码，需要单独评估 AGPL 义务 |

## 推荐技术路线

### 桌面壳

使用 **Tauri 2 + Rust**，Windows 首发，WebView2 显示透明、无边框、置顶窗口。Rust 进程负责网络、权限和系统操作，前端只渲染桌宠。桌面空闲时暂停高频动画，降低 CPU 和 GPU 占用。

### 局域网通信

第一阶段使用本机 HTTP + SSE 验证消息交互。正式版建议：

1. UDP 广播或 mDNS 做设备发现
2. 每个桌宠在局域网监听一个随机端口
3. 配对时显示一次性 6 位验证码
4. 配对后使用设备公钥和 HMAC 校验消息
5. 消息通过 WebSocket 或带长度帧的 TCP 长连接传输
6. 没有直连条件时再选择可配置的中继服务

局域网消息默认只在局域网传输。云端同步应是用户主动开启的选项。

### API Key

不要把 Key 写入前端代码。使用 Windows Credential Manager 或 DPAPI 加密保存，按 Provider 保存：

- OpenAI 兼容接口
- Anthropic 兼容接口
- Ollama 本地接口
- 用户自定义的 `baseURL`、模型名、请求头和 Key

网络消息和模型请求使用不同的权限开关，避免“能聊天”自动获得“能操作电脑”的权限。

### 电脑操作

采用显式工具白名单。每个动作都先生成结构化意图，再由本地权限层执行。高风险动作需要确认，例如删除文件、发送消息、执行命令、付款、修改系统设置。建议先支持：

- 打开应用和网址
- 读取当前前台窗口标题
- 截图后交给模型识别
- 键盘鼠标操作的限时会话

### 壁纸互动

不要持续做全屏视觉识别。Windows 端先读取当前壁纸路径，对静态壁纸做一次缩略图分析并缓存结果。第一阶段提取颜色、亮度、主色和简单标签，例如“夜景、海边、动漫、森林”。只有壁纸变化或用户主动刷新时才重新分析。

### 内存预算

目标是空闲常驻 **60 MB 以内**，不含外部模型。达到方式：

- Tauri，不使用 Electron
- 只保留一个桌宠窗口和一个 Rust 进程
- SSE/WebSocket 单连接，禁止轮询
- 动画使用小尺寸 WebP/APNG 或精灵图
- 屏幕和壁纸分析按需启动，完成后释放
- 模型默认走远端或 Ollama，桌面端不内置大模型

## 分阶段交付

### M0 局域网社交原型

- 设备加入和名称设置
- 消息发送、接收、广播和私聊
- 头顶气泡、消息队列、点击动作
- 断线重连和消息去重

### M1 Windows 桌面壳

- Tauri 透明窗口、托盘、开机启动
- 全局快捷键和鼠标穿透开关
- 本地消息数据库
- 基础动画状态机

### M2 AI 和自定义 Key

- Provider 配置页
- 碎碎念调度器
- 对话上下文和隐私设置
- 工具调用权限层

### M3 壁纸与桌面互动

- 壁纸路径变化监听
- 缩略图标签和主题反应
- 可玩互动和社交关系状态

## 当前原型的边界

当前原型为了零依赖和快速验证，使用浏览器页面代替透明桌宠窗口，使用 SSE 代替最终的加密长连接。它可以验证局域网消息和气泡体验，但还没有实现 Windows 系统操作、壁纸识别、加密配对和 Tauri 打包。
