# FNA Linux 原生库

- HEAD `8c71019b61e95acea0941b394c12c4d44d910c03`
- 命令 `curl -fsSL --max-time 25 https://raw.githubusercontent.com/wiki/FNA-XNA/FNA/1%3A-Setting-Up-FNA.md` 在沙箱内无法连接本机代理，授权联网后该旧地址返回 404。安装文档现位于 `https://fna-xna.github.io/docs/1%3A-Setting-Up-FNA/`。
- 命令 `ldd .local/fna/lib64/*.so*` 无法从常规查找路径解析 FAudio、FNA3D 依赖的 SDL3。启动进程时用 `LD_LIBRARY_PATH` 加入 `.local/fna/lib64` 后，`ldd -r` 能解析全部依赖。
- FNA 26.12 的 Linux 映射查找 `libdav1dfile.so.0`，上游产物名为 `libdav1dfile.so`。在同一目录加入兼容符号链接后，FNA 的 `.NET 8` 绑定可调用 `df_linked_version`。
