# Litematica

《冰与火之舞》（A Dance of Fire and Ice，ADOFAI）投影模组。

## 功能

- **背包** —— 把选中的砖块(连同事件与砖块附着装饰)保存为可复用投影。
  - 选中砖块后,按住 **Alt + 鼠标右键** 蓄力约 1 秒即可保存。
  - 关卡设置的 **Backpack** 标签以可滚动缩略图卡片展示、重命名、删除与插入已保存投影。
  - **插入(Paste)** 会进入就位状态,并在鼠标悬停的砖块上实时渲染一条与真实插入结果完全一致的**半透明全息路径与幽灵砖块**。点击任意砖块即在**其后**插入该投影,Esc 取消;整次插入可一次撤销还原。
  - 蓝图存储在关卡同级 `.litematica/<关卡名>.backpack.json`。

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
