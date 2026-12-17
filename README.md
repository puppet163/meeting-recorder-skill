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

## 0.4.0 发言人和旧稿校对

录音中、暂停时或会后点「发言人」，选一句完整发言。手填姓名和角色，或导入 UTF-8 CSV、TXT 名单后搜索点选。每行一个人，可写成「赵晨,主持人」，也支持制表符分隔，首行可写「姓名,角色」。同名不同角色分开保留。同名同角色视作同一人，重名时请在角色里加部门等区分信息。

仅标注这句不会保存新声纹。「标注并记住声音」会从选中的发言登记或更新本机声纹，请先告知本人，尽量选几秒清晰的单人发言。后续识别显示候选，需要人工核对。录音、声纹和 AI 数据范围仅作提示，无需勾选。

打开已结束的旧会议，点桌面「重匹配」或网页「发言人」里的「重新匹配旧稿」。需要原始录音、分段记录、声纹组件和已记住的声音。先预览再应用所选建议，仅修改发言人标签。手改或无法唯一定位的段落会跳过。可撤销上次匹配，后续有校订时会阻止撤销以免覆盖。修改后请重新整理纪要。

## 语音模型与 Agent 换模

0.3.0 加入弱声检测、识别副本增益和四个可切换引擎。录音和声纹保留原始输入。字幕按停顿或约 6 秒分段，录音文件导入时连续发言最多保留约 15 秒上下文。多人同时说话、混响、削波或录音里缺失的声音仍可能影响转写。

普通话会议建议先试 **SenseVoice Small**，中英夹杂可试 **X-ASR**，纯中文精转可交叉核对 **Zipformer CTC**。详见[六款模型实测](docs/asr-benchmark.md)与 [Skill 选型表](skill/meeting-recorder/SKILL.md)。

程序不自动下载模型。阅读[第三方组件说明](THIRD_PARTY.md)并同意对应许可后，在源码根目录按需安装。仅安装脚本需要 Python 3.10+。PowerShell 示例假设使用默认的 Skill 目录，若设置过 MEETING_MODELS，先用 models list 查看实际的 directory。

```powershell
$exe = ".\dist\meeting-recorder\scripts\meeting.exe"
& $exe models list
$dir = ".\dist\meeting-recorder\scripts\models"
py -3 tools\get_models.py $dir --profile sense --download
& $exe models recommend meeting
& $exe models check sense
& $exe models use sense
& $exe doctor
```

可重复传入 --profile 追加 xasr、zhpro、zhmeet、zh、bi。首次安装还会下载约 34 MB 的共享运行库和声纹组件。已有文件先核对摘要，匹配则复用，冲突则停止。若希望保留旧设置，导入时只给这一场指定模型，例如 `& $exe import "C:\Audio\meeting.wav" "例会" --model sense`。用 `& $exe models rollback` 恢复上一次默认选择。桌面端「录音与模型」同样可以选择已安装模型。模型切换不打断当前录制。

## 怎样协作

| 启动方式 | 如何处理 | 适合的场景 |
| --- | --- | --- |
| 本地规则 | 摘取原话，标为「未处理」 | 不使用模型，只保留线索 |
| 本机 AI | 在「设置与模型」填写回环端口和模型名 | 翻译、纪要、跨场分析 |
| Skill 手动领取 | 网页提交任务后，让 Agent 按技能说明领取、分段取证、回传 | 复用当前对话中的 Agent |
| 自动处理 | 选择已登录的 Codex CLI 或实现协议的可信程序 | 网页发起后由本机程序接单 |

自动处理会启动独立会话，不继承聊天记忆。只支持 MCP 的宿主需另行适配。内置 Codex 依赖已安装 CLI 的版本和账号能力。Agent 历史分析单次最多 50 场，过长请按日期拆分。参阅[技能说明](skill/meeting-recorder/SKILL.md)、[接口协议](docs/agent-jobs.md)和[使用说明](使用说明.txt)。

### 结果怎么读

- **未处理**　没有得到有效 AI 标注，或只导出了原始逐字稿。
- **部分处理**　部分条目由规则补充。请对照时间和原句检查。
- **待核对**　已收到有效标注。程序校验原话、姓名和期限等字段，不能保证结论正确。跨场分析仍需人工核实。

## 隐私与限制

录音、逐字稿、声纹、任务和缓存以明文保存于当前用户的本地应用数据目录 `LocalMeeting`，也可在启动前设置 `MEETING_HOME`。避免共享或同步目录。录音程序、网页服务和本机 AI 接口用途不同，网页仅监听本机。请勿分享带临时凭证的启动链接。

**本机 Agent 也可能使用云端 AI。** 提交前请核实接收方、资料范围及费用。取消不能收回已经发送的内容。仅选择可信的 EXE，当前用户的文件权限同样适用于这些程序。语音身份为候选，不能用于身份认证。重叠人声、环境噪声、设备故障或磁盘写满均可能影响结果。

## 开发与许可

[本地验证方法](docs/testing.md) · [English guide](README.en.md) · [Apache-2.0](LICENSE)

许可证适用于本仓库的原创内容。第三方组件和权重遵循各自许可。提交问题时只使用虚构样本，请勿上传会议资料或密钥。
