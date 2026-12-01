# 偶偶写作 · Writing Pet

偶偶是一个 Windows 常驻置顶的写作伙伴。你在支持的编辑器里写字，它在旁边检查拼写、语法和措辞。首次打开时，浮窗和托盘都显示「偶偶写作」。

## 安装

1. 在 [GitHub Releases](https://github.com/MinecaptainS/writing-pet/releases/latest) 下载 **WritingPet-Windows.zip**，解压整个文件夹。
2. 使用 64 位 Windows 10 或 11，安装 [Node.js 22 或更新版本](https://nodejs.org/zh-cn/download)。程序也会尝试使用 Codex 桌面版已安装的 Node 运行时。
3. 双击 **WritingPet.exe**，切回编辑器开始写。保留同目录的 `engine` 文件夹。

## 设置自己的宠物和账号

- **名字与头像**　默认名字是「偶偶」。想换名字或头像时，点浮窗左上角的头像，或右键托盘头像选择「伙伴设置」。保存后，窗口和托盘会显示你选的名字加上「写作」。头像支持 PNG/JPEG/BMP，居中裁成正方形，和名字一起保存在当前 Windows 用户的 `%LOCALAPPDATA%\WritingPet\pet.json`。
- **自己的 Codex 账号**　安装 [官方 Codex CLI](https://developers.openai.com/codex/cli/) 或支持的 Codex 桌面版。首次使用时在「伙伴设置」点「连接我的 Codex」，完成官方 ChatGPT 登录。如果这台电脑的 CLI 已登录，可以直接使用。可用 `codex login status` 确认身份验证方式。每位用户的润色请求使用其本机登录账号的 Codex 额度。
- **开启 GPT**　默认只在本机校对。点「GPT 关」切到「GPT 开」后，新写完的句子可通过本机 Codex CLI 润色。一次只跑一个请求；GPT 忙时、本次输入一次完成多句时，或句子包含网页链接、邮箱或文件路径时，仅在本机校对。GPT 每次最多新增两条，明显改动数字、代码或否定表述的建议会被过滤。拼写、语法、措辞和 GPT 建议合计最多保留五条，第六条加入时自动移除第一条。退出程序就清空写作历史。

## 写作时

本地拼写检查在单词结束或停顿后运行，英文校对使用 [Harper](https://github.com/Automattic/harper)，中文有少量规则。输入句末标点或换行后检查整句。建议按序号显示，可以拖动底边拉高、滚动查看或复制 GPT 成稿。

程序用 Windows UI Automation 读取当前编辑框的光标上下文，跳过密码框。应用能否被检查取决于其是否提供可编辑文本接口。浮窗可以暂停或退出。GPT 使用官方 CLI 的临时会话，OpenAI 端的数据处理和额度遵循使用者的账号设置。

## 从源码构建

在 64 位 Windows、含 .NET Framework 4.x 编译器和 `tar.exe` 的环境中，从仓库目录运行以下命令。测试需要 Node.js。

```powershell
.\build.ps1 -Test
```

脚本下载固定版本的 Harper 3.2.0 并校验 SHA-512，调用系统 C# 编译器，输出 `dist/WritingPet-Windows.zip`。也可以通过 `-HarperArchive` 指定同版本的本地 npm 压缩包。发行包的 `engine/Harper-LICENSE.txt` 和 `engine/Harper-README.md` 随附上游许可与说明。
