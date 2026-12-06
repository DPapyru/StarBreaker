# .NET 8 离线验证

## 失败命令

- `git rev-parse HEAD` → `f9924648932f74f2432615bffa3c10fa31221502`
- `dotnet run --project /tmp/starbreaker-entity.frDoWV/Verify.csproj --configuration Release`
- NuGet 访问 `https://api.nuget.org/v3/index.json` 时遇到代理权限错误。

## 已验证的修复

- `git rev-parse HEAD` → `f9924648932f74f2432615bffa3c10fa31221502`
- `git diff` 对应的修复范围为验证命令参数，无项目文件改动。

```diff
-dotnet run --project /tmp/starbreaker-entity.frDoWV/Verify.csproj --configuration Release
+dotnet run --project /tmp/starbreaker-entity.frDoWV/Verify.csproj --configuration Release -p:NuGetAudit=false -p:RestoreSources=/tmp
```

无外部包依赖时，关闭本次 NuGet 审计并指定本地还原源。Release 验证程序输出 `Entity lifecycle checks passed.`。
