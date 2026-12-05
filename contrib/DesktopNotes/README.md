# GlassDesk 桌面便签

在新版 GlassDesk 中打开「设置 → 插件」，导入桌面便签插件包，然后从卡片上的「设置」打开桌面便签。

- 在桌面便签的插件设置中录制新建快捷键。默认按 `Ctrl+Alt+N` 可以新建便签。
- 拖动标题栏移动便签，拖动右下角调整大小。图钉锁住位置和大小，固定后图钉变为实心。再点一次可解锁。
- 点击「设置」展开样式面板，可调整背景颜色和透明度、宽高、字体、字号、文字颜色和置顶状态。
- 「×」删除当前便签及正文。托盘菜单可以新建、显示其余便签或退出。

每张便签的文字、样式、位置和固定状态都会自动保存在当前插件运行目录的 `notes.json`。GlassDesk 导出的插件备份包含插件程序。便签记录由此工具保存在当前配置内。

## 构建

本项目使用 .NET Framework 4.8 和 WPF。程序与界面资源都打包在一个可执行文件里。GlassDesk 的 `tool` 插件格式使用 ZIP 根目录的 `manifest.json` 与 `tool.exe`。

```powershell
dotnet build contrib/DesktopNotes/GlassDesk.DesktopNotes.csproj -c Release
dotnet test tests/GlassDesk.DesktopNotes.Tests/GlassDesk.DesktopNotes.Tests.csproj -c Release
```

将编译出的 `GlassDesk.DesktopNotes.exe` 作为 `tool.exe` 与本目录的 `manifest.json` 压缩成一个 ZIP，再把文件后缀改为 `.gdplugin`。
