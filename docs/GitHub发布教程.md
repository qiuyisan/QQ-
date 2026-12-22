# 把 QQ 轻提醒发布到 GitHub 的完整教程

本教程以当前项目目录 `C:\Users\Administrator\Documents\deepseek-harness\default-workspace` 为例，从注册仓库一直走到上传完成。命令默认使用 Windows 的 PowerShell。

> 这台电脑目前没有安装 `git` 和 `gh`。下面只需要安装 **Git for Windows**，不需要安装 `gh`。

## 0. 上传前的准备

### 0.1 选一个开源许可证

公开仓库不等于“已开源”：如果没有 `LICENSE` 文件，默认是“保留所有权利”，别人不能合法地复用你的代码。

- 想简单、宽松：选 **MIT License**（最常见）。
- 想额外包含专利授权条款：选 **Apache-2.0**。

建议在上传完成后（或上传前）给仓库加一个许可证：

1. 打开 GitHub 上的仓库首页。
2. 点 **Add file → Create new file**。
3. 文件名填 `LICENSE`。
4. 点右侧的 **Choose a license template**，选 **MIT License**，填写年份和你的名字（或 GitHub 用户名），然后点 **Review and submit** → **Commit changes**。
5. 回到本地仓库执行 `git pull --rebase origin main`，把 GitHub 上刚创建的提交拉下来。

加完后，可以把 [README.md](../README.md) 末尾“许可证与参考”里的口语化描述改成“本项目采用 MIT License，详见 LICENSE”。这不是上传成功的前提，但推荐做。

### 0.2 已准备好的 `.gitignore`

项目根目录已经创建了 [.gitignore](../.gitignore)，会忽略：

- `tests/bin/`：测试时重新生成的临时程序和测试配置；
- `.vs/`、`*.user`、`*.suo`、`*.tmp`、`*~`：Visual Studio / 编辑器临时文件。

为了让你第一次上传后 README 里的程序下载链接直接可用，这个 `.gitignore` **暂时没有忽略 `dist/`**。以后想改成“仓库只放源码、安装包只放 Releases”，可以按第 7 节的进阶方法处理。

### 0.3 隐私与来源检查

这个项目已经检查过：源码、说明和脚本里没有 QQ 号、聊天记录、QQ 数据库密钥或本机配置。程序的真实配置和日志在 `%LOCALAPPDATA%\QQLightNotify\`，不在项目目录里，不要额外上传它们。

`src/ref/` 下的三个 `.winmd` 是 Microsoft `Microsoft.Windows.SDK.Contracts` 的编译引用元数据，来源和许可链接写在该目录的 [README.txt](../src/ref/README.txt)。为了克隆后能直接运行 `build.ps1`，第一次上传请保留 `src/ref/`。

## 1. 在 GitHub 上创建仓库

1. 登录 [GitHub](https://github.com/)（没有账号先注册并验证邮箱）。
2. 打开 [https://github.com/new](https://github.com/new)。
3. 按下表填写：

   | 项目 | 建议填写 |
   |---|---|
   | Owner | 你的账号 |
   | Repository name | `qq-light-notify` |
   | Description | `Windows 托盘小工具：QQ 新消息浮窗，显示发送者与 10 字摘要（基于 Windows 通知监听）` |
   | Visibility | **Public** |

4. **不要勾选** “Add a README file”“Add .gitignore”“Choose a license”。本地已经有这些文件，空仓库能避免第一次推送时冲突。
5. 点击 **Create repository**。
6. 在新页面复制 HTTPS 地址，形如：

   ```text
   https://github.com/YOUR_NAME/qq-light-notify.git
   ```

   把 `YOUR_NAME` 换成你的 GitHub 用户名。下面的命令按你的实际用户名和仓库名替换。

## 2. 安装并配置 Git

当前电脑还没有 `git`，先在 PowerShell 中安装（或从 [git-scm.com](https://git-scm.com/download/win) 下载安装）：

```powershell
winget install --id Git.Git -e --source winget
```

安装完成后 **关闭并重新打开 PowerShell**，检查版本：

```powershell
git --version
```

然后配置提交时显示的名字和邮箱（只做一次，全局生效）：

```powershell
git config --global user.name "你的名字或GitHub昵称"
git config --global user.email "你的GitHub邮箱"
```

如果不想公开真实邮箱，可以在 GitHub 的 **Settings → Emails** 勾选 “Keep my email addresses private”，使用页面给出的 `数字+用户名@users.noreply.github.com` 地址。

## 3. 本地初始化并完成第一次上传

打开 PowerShell，逐段执行。第一行进入本项目目录：

```powershell
cd "C:\Users\Administrator\Documents\deepseek-harness\default-workspace"
```

初始化本地仓库并把默认分支命名为 `main`：

```powershell
git init
git branch -M main
```

先看 Git 会跟踪哪些文件（此时是未跟踪列表）：

```powershell
git status --short
```

把所有项目文件加入暂存区，再检查一次：

```powershell
git add .
git status --short
```

预期能看到 `README.md`、`build.ps1`、`src/`、`docs/`、`dist/`、`tests/`、`tools/`、`USAGE.txt`、`.gitignore` 等；不应看到 `tests/bin/` 里的测试产物。

提交到本地 Git 历史：

```powershell
git commit -m "feat: initial release of QQ Light Notify"
```

关联你在第 1 步创建的远程仓库（把 `YOUR_NAME` 和仓库名换成实际值）：

```powershell
git remote add origin https://github.com/YOUR_NAME/qq-light-notify.git
```

检查远程地址是否正确：

```powershell
git remote -v
```

第一次推送并让本地 `main` 跟踪远程 `main`：

```powershell
git push -u origin main
```

### 第一次推送时的登录

Git for Windows 自带 **Git Credential Manager**。第一次 `git push` 通常会弹出窗口或打开浏览器，让你登录 GitHub 并授权；授权后凭据会由 Windows 凭据管理器保存。

注意：

- 不要输入 GitHub 的登录密码作为 Git 密码——GitHub 已不支持用账号密码推送。
- 浏览器授权失败的话，可以在 GitHub **Settings → Developer settings → Personal access tokens** 创建令牌，用它作为 HTTPS 密码（只勾选这个仓库所需的 Contents 权限 / `repo` 权限，并妥善保管）。
- 看到类似 `branch 'main' set up to track 'origin/main'` 即表示推送成功。

## 4. 在 GitHub 网页上验收

刷新 `https://github.com/YOUR_NAME/qq-light-notify`：

- [ ] 页面显示 `README.md`，并且两张预览图能正常显示（`docs/preview-overlay.png`、`docs/preview-settings.png`）。
- [ ] 文件列表包含 `src/`、`build.ps1`、`tests/`、`tools/`、`docs/`、`dist/`、`USAGE.txt`、`.gitignore`。
- [ ] 点进 `dist/` 能看到 `QQLightNotify.exe` 和 `QQLightNotify-1.0.1.zip`。
- [ ] 点 **Add file → Create new file** 可以顺手检查文件；`LICENSE` 还没添加的话，现在按第 0.1 节添加。
- [ ] 点仓库首页右上角齿轮（About）填写简介和 Topics，例如：`windows`、`qq`、`wpf`、`notification-listener`、`desktop-app`、`csharp`。

到这里，上传已经完成。

## 5. 之后如何更新

每次改代码后：

```powershell
git status
git diff --stat
git add .
git commit -m "fix: 用一句话说明这次改了什么"
git push
```

如果之前在 GitHub 网页上直接改过 README 或 `LICENSE`，先拉取：

```powershell
git pull --rebase origin main
```

重新构建并更新发布包：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Zip
git add .
git commit -m "build: refresh packaged release"
git push
```

## 6. 常见错误排查

| 现象 | 原因与处理 |
|---|---|
| `git : 无法将“git”项识别为 cmdlet...` | Git 还没装好，或装完没有重新打开 PowerShell。重开终端，运行 `git --version` 确认。 |
| `Author identity unknown` / `Please tell me who you are` | 没配置提交身份。执行第 2 节的 `git config --global user.name/user.email`。 |
| `remote origin already exists` | 远程已配置过。用 `git remote set-url origin https://github.com/YOUR_NAME/qq-light-notify.git` 改成正确地址。 |
| `[rejected] main -> main (fetch first)` 或 `Updates were rejected` | 远程仓库不是空的（常见于创建时勾选了 README/许可证）。最简单的做法：删掉这个 GitHub 仓库，重新创建一个空仓库再推送；或者执行 `git pull --rebase origin main`，解决冲突后再 `git push -u origin main`。 |
| `Authentication failed` / `Support for password authentication was removed` | 不要用账号密码；让 Git Credential Manager 走浏览器登录，或使用 Personal Access Token。 |
| GitHub 上 README 的图片裂了 | 确认 `docs/` 已提交并且路径大小写一致。现在 `.gitignore` 没忽略 `docs/`。 |
| 克隆后编译提示找不到 `src\ref\Windows.WinMD` | 不要把 `src/ref/` 删掉或加入忽略；它是 `build.ps1` 的编译引用。 |
| 误把 `tests/bin/` 或本机日志/配置提交了 | `tests/bin/` 已被 `.gitignore` 忽略；如果日志/配置真的被跟踪，可用 `git rm -r --cached 路径` 取消跟踪并提交。**令牌、密码一旦提交过，必须立即吊销并更换**，只删除当前文件不能抹掉 Git 历史。 |

## 7. 进阶：用 GitHub Releases 托管安装包

第一次上传保留 `dist/` 是最省事的做法。如果你希望仓库只保存源码，可以把 Windows 程序和压缩包改为从 **Releases** 下载：

1. 在 GitHub 仓库首页右侧点 **Releases → Draft a new release**。
2. Tag 填 `v1.0.1`，选择创建新 tag；标题填 `QQ 轻提醒 v1.0.1`。
3. 把 `dist\QQLightNotify-1.0.1.zip` 拖到附件区域上传，写一句更新说明，点 **Publish release**。
4. 复制该 Release 的下载链接，把 `README.md` 和 `USAGE.txt` 里指向 `dist/QQLightNotify.exe`、`dist/QQLightNotify-1.0.1.zip` 的相对路径换成 Release 链接。
5. 在本地执行：

   ```powershell
   git rm -r --cached dist
   ```

   把 `.gitignore` 末尾的 `# dist/` 改成 `dist/`，然后 `git add .`、`git commit -m "docs: distribute binaries via GitHub Releases"`、`git push`。

不执行第 7 节也完全不影响使用和开源；它只是让仓库的长期维护更规范。

## 8. 最后检查清单

- [ ] 仓库可见性为 Public，首页 README 与图片正常显示。
- [ ] `LICENSE` 已创建（MIT 或 Apache-2.0 等，按你的意愿）。
- [ ] `build.ps1`、`src/`、`tests/`、`tools/`、`docs/`、`dist/`、`USAGE.txt` 都在仓库中。
- [ ] 没有提交本机配置、日志、QQ 号、聊天内容、访问令牌或密码。
- [ ] 仓库简介和 Topics 已填写；需要的话已在 Releases 上传压缩包。
