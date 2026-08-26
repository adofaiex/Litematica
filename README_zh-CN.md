# Litematica

《冰与火之舞》（A Dance of Fire and Ice，ADOFAI）投影模组。

## 功能

开发中——项目骨架已就绪（Harmony 补丁生命周期、设置界面、i18n、多加载器支持），玩法功能逐步实现中。

## 支持的加载器

UnityModManager、MelonLoader、BepInEx

## 支持的游戏版本

≥ 3.1.0

## 构建

先在 `.env` 中配置游戏路径（参见 `.env.example`）：

```cmd
dotnet build -c Release
```

部署并启动指定加载器的游戏：

```cmd
dotnet build -c Release -p:Loader=UMM
```

将 `out/` 打包到 `dist/`：

```cmd
scripts\pack.cmd
```

## 版本管理

所有元数据（ModId、版本号、作者等）统一在 `core/BuildInfo.cs` 中维护；
构建时 `Directory.Build.props` 会自动提取并注入全部 csproj，
MelonLoader / BepInEx 的清单也直接引用同一批常量。
发布时只需同步修改根目录 `Info.json`（UMM 静态清单）的 Id/Version。

## 许可证

GPL-3.0-or-later
