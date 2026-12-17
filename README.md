<div align="center">
  <img src="docs/mark.svg" width="76" alt="会议录音助手">
  <h1>会议录音助手</h1>
  <p>在 Windows 上录音、转写和回听，把选中的会议交给 Agent 整理。</p>
  <p><a href="README.en.md">English</a>　·　<a href="#快速开始">快速开始</a>　·　<a href="docs/agent-jobs.md">Agent 协议</a>　·　<a href="THIRD_PARTY.md">模型与许可</a></p>
</div>

![使用虚构评审会议展示的本机浏览器工作台](docs/workspace.jpg)

录音由独立进程负责。即使发起录音的 Agent 退出，仍可从桌面继续录制和保存。录音与逐字稿存放在本机，处理时可以选择规则、本机模型接口，或已授权的 Agent。

## 快速开始

适用于 **Windows x64、.NET Framework 4.8、Windows PowerShell 5.1**。界面以中文为主。无需注册本应用账号。源代码包不包含模型或预编译程序。

1. 下载并解压本仓库，或用 Git 克隆到本机固定磁盘。在可信的源码目录双击 `build.cmd`，或在 PowerShell 运行 `.\build.ps1`。若策略限制脚本执行，请先由设备管理员检查。再次编译可指定新的输出目录，例如 `.\build.ps1 -Output dist2`。
2. 打开 `dist\meeting-recorder\scripts\MeetingDesk.exe`。可先用虚构内容的 WAV 导入测试。录音和登记声纹前请征得参与者同意。
3. 点击「网页与 Agent」在本机浏览器打开工作台。桌面可回听、校订、登记发言人，网页可查看字幕、管理任务或导出 Word、PDF 和 HTML。
4. 如需安装 Skill，把 `dist\meeting-recorder.zip` 导入支持本机 Windows 命令的宿主，或按宿主说明放入解压后的技能文件夹。模型单独安装。

### 语音模型

没有可用的识别引擎时仍可录音。默认模式会尝试系统简体中文识别器。需要离线模型或声纹功能时，先阅读[组件说明](THIRD_PARTY.md)，再任选下列一条命令。这里从仓库根目录运行，需要 Python 3.10 或以上。

```powershell
# 中文转写和声纹，下载约 55 MB
py -3 tools\get_models.py dist\meeting-recorder\scripts\models --download

# 或者一开始就选中英双语转写、中文转写和声纹，合计约 254 MB
py -3 tools\get_models.py dist\meeting-recorder\scripts\models --download --bilingual
```

软件不会自行下载。安装器只写入新目录，先校验再写入。独立模型目录可用 `MEETING_MODELS` 指定，桌面和 Agent 需要指向同一个目录。装好后运行自检。

```powershell
.\dist\meeting-recorder\scripts\meeting.exe doctor
```

## 怎样协作

| 启动方式 | 如何处理 | 适合的场景 |
| --- | --- | --- |
| 本地规则 | 摘取原话，标为「未处理」 | 不使用模型，只保留线索 |
| 本机 AI | 在「设置与模型」填写回环端口和模型名 | 翻译、纪要、跨场分析 |
| Skill 手动领取 | 网页确认任务后，让 Agent 按技能说明领取、分段取证、回传 | 复用当前对话中的 Agent |
| 自动处理 | 选择已登录的 Codex CLI 或实现协议的可信程序 | 网页发起后由本机程序接单 |

自动处理会启动独立会话，不继承聊天记忆。只支持 MCP 的宿主需另行适配。内置 Codex 依赖已安装 CLI 的版本和账号能力。Agent 历史分析单次最多 50 场，过长请按日期拆分。参阅[技能说明](skill/meeting-recorder/SKILL.md)、[接口协议](docs/agent-jobs.md)和[使用说明](使用说明.txt)。

### 结果怎么读

- **未处理**　没有得到有效 AI 标注，或只导出了原始逐字稿。
- **部分处理**　部分条目由规则补充。请对照时间和原句检查。
- **待核对**　已收到有效标注。程序校验原话、姓名和期限等字段，不能保证结论正确。跨场分析仍需人工核实。

## 隐私与限制

录音、逐字稿、声纹、任务和缓存以明文保存于当前用户的本地应用数据目录 `LocalMeeting`，也可在启动前设置 `MEETING_HOME`。避免共享或同步目录。录音程序、网页服务和本机 AI 接口用途不同，网页仅监听本机。请勿分享带临时凭证的启动链接。

**本机 Agent 也可能使用云端 AI。** 确认前请核实接收方、资料范围及费用。取消不能收回已经发送的内容。仅选择可信的 EXE，当前用户的文件权限同样适用于这些程序。语音身份为候选，不能用于身份认证。重叠人声、环境噪声、设备故障或磁盘写满均可能影响结果。

## 开发与许可

[本地验证方法](docs/testing.md) · [English guide](README.en.md) · [Apache-2.0](LICENSE)

许可证适用于本仓库的原创内容。第三方组件和权重遵循各自许可。提交问题时只使用虚构样本，请勿上传会议资料或密钥。
