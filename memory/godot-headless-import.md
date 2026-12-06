# Godot Mono 无界面导入的端口权限错误

- HEAD `9b6f02f65108cea86aad6868acb08fd340fad00d`
- 命令 `"$godot_bin" --headless --path src/game --editor --import`，`godot_bin` 为本机 Godot Mono 可执行文件。
- 禁止创建 TCP 套接字的沙箱会触发 `SocketException (13): Permission denied`。编辑器仍完成导入并返回 0。
- 用 `"$godot_bin" --headless --path src/game --quit-after 2` 验证主场景可以启动。
