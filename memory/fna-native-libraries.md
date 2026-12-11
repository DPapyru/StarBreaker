# FNA Linux 原生库

- HEAD `8c71019b61e95acea0941b394c12c4d44d910c03`
- 命令 `curl -fsSL --max-time 25 https://raw.githubusercontent.com/wiki/FNA-XNA/FNA/1%3A-Setting-Up-FNA.md` 在沙箱内无法连接本机代理，授权联网后该旧地址返回 404。安装文档现位于 `https://fna-xna.github.io/docs/1%3A-Setting-Up-FNA/`。
- 命令 `ldd .local/fna/lib64/*.so*` 无法从常规查找路径解析 FAudio、FNA3D 依赖的 SDL3。启动进程时用 `LD_LIBRARY_PATH` 加入 `.local/fna/lib64` 后，`ldd -r` 能解析全部依赖。
- FNA 26.12 的 Linux 映射查找 `libdav1dfile.so.0`，上游产物名为 `libdav1dfile.so`。在同一目录加入兼容符号链接后，FNA 的 `.NET 8` 绑定可调用 `df_linked_version`。

- HEAD `d74bdd2c1667881218eeecd59e4d2ef70802cca7`
- 命令 `cat coding-docs/项目规范.md memory/README.md coding-docs/To-AGENT-记忆.md` 找不到索引。用 `git ls-files memory` 定位并直接读取 `memory/fna-native-libraries.md`。
- 命令 `gh issue list --repo DPapyru/StarBreaker --state open --limit 50 --json number,title,url` 在沙箱内无法连接本机代理。通过授权网络以相同命令重试后成功取得 Issue 列表。这两项处理均无需修改游戏代码或配置。
- 命令 `dotnet build /tmp/starbreaker-fna-check.*/Check.csproj -p:NuGetAudit=false` 返回退出码 1，输出 0 条错误。改用 `dotnet build /tmp/starbreaker-fna-check.*/Check.csproj --no-restore -m:1 -nr:false -p:UseSharedCompilation=false -v:diag` 成功编译临时检查程序，无需修改项目配置。通过 SDL 离屏 OpenGL 运行，实体坐标从 X=2 变为 X=46，画面包含 576 个蓝色像素，释放游戏后实体槽位已清理。
- 命令 `bash src/game/start.sh` 从仓库根目录运行时找不到项目文件。命令 `bash ./start.sh` 从游戏目录运行时找不到 `libSDL3.so.0`。直接执行原脚本会因缺少解释器声明而报 `Exec format error`。脚本加上 `#!/bin/sh` 后按脚本位置定位项目和原生库，从仓库根目录、游戏目录和 `/tmp` 均通过 SDL 离屏启动验证。

- HEAD `dca470fc5c71ffd43c80cdc50c69296b2cfb34b8`
- 命令 `GH_PROMPT_DISABLED=1 gh issue list --repo DPapyru/StarBreaker --state all --search 'UI in:title' --limit 30 --json number,title,state,url` 在沙箱内无法连接本机代理。授权联网后用 `gh issue list --repo DPapyru/StarBreaker --state all --limit 100 --json number,title,state,url` 成功取得条目。
- 命令 `SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy FNA3D_FORCE_DRIVER=OpenGL LD_LIBRARY_PATH="$PWD/.local/fna/lib64" dotnet /tmp/starbreaker-ui-check.jJ8Il8/bin/Debug/net8.0/Check.dll` 在 `RunOneFrame()` 结束后从后备缓冲区读回黑色。临时程序改为在 `RenderTarget2D` 中调用游戏绘制并读回像素，且显式设置游戏为激活状态，验证了按钮移入、点击、移出和取消点击。游戏代码和配置无须为此调整。

- 失败的命令行
  - `git rev-parse HEAD`: `acd38b61f6ac115b0a8d1221a0df48bafaf659e0`
  - 命令: `gh issue view 56 --comments`（沙箱内提示需 `gh auth login`，退出码 4；授权联网后返回退出码 1：`GraphQL: Projects (classic) is being deprecated in favor of the new Projects experience... (repository.issue.projectCards)`）
- 执行的修复
  - `git rev-parse HEAD`: `acd38b61f6ac115b0a8d1221a0df48bafaf659e0`
  - `git diff`: 无仓库文件修改
  - 描述: 在授权网络下改用 `gh issue view 56 --repo DPapyru/StarBreaker --json number,title,state,body,comments,labels,url`，显式指定 `--json` 字段绕过已废弃的 `projectCards` 查询并成功获取 Issue #56。

- 失败的命令行
  - `git rev-parse HEAD`: `7eef24017ba5d57b8e8f3284dd8f195c7b50bc4b`
  - 命令: `git checkout -b refactor/58-tile-struct-optimization` 与 `git add ...`（沙箱内提示 `unable to create directory for .git/refs/heads/...` / `无法创建 .git/index.lock：只读文件系统`，退出码 128）
- 执行的修复
  - `git rev-parse HEAD`: `7eef24017ba5d57b8e8f3284dd8f195c7b50bc4b`
  - `git diff`: 无仓库文件修改
  - 描述: 沙箱将 `.git/` 挂载为只读目录，改用授权执行模式运行写 `.git/` 的 Git 命令（如 `checkout -b`、`add`、`commit`、`push`）后均成功完成。
