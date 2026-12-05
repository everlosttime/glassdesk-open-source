# GlassDesk 本地插件

打开「设置 → 插件」管理本机插件。

- 第一次添加插件时，点「导入插件」打开收到的 `.gdplugin`。也可以用「打开插件文件夹」，把插件包放进去，返回设置时会重新识别。
- 在原来的安装目录覆盖升级时，会保留插件和启用状态。单独导入同一个插件的新版可以更新它。换电脑、重新安装到新目录或清空数据前，点「导出插件备份」，把 `.gdplugins` 文件保存到数据目录外。安装好后用「导入插件」打开它。恢复备份时，已有同标识插件会保留当前版本和启用状态。
- 启动台分类插件在列表里启用后，可到「设置 → 启动台 → 整理已有项目」预览效果。已有手动分组会保留。独立工具用列表里的「运行」打开。
- 「桌面便签」的「设置」提供打开便签和录制新建快捷键。便签上的「设置」可调整字体、背景和置顶。
- 「奶娃回收站（桌宠）」首次导入后会自动启用。从插件卡片的「设置」调整大小、音量、文件拖放和全屏隐藏。
- 「前台调度（测试版）」的「设置」提供启停、选窗和快捷键。旧版已启用前台调度时，升级会迁移为已安装且已启用的插件。停用或移除插件会释放已加入的窗口及快捷键，录制好的快捷键会保留。
- 系统设置与布局使用「创建备份」。本地插件包及启用的分类规则使用「导出插件备份」。

分享单个插件时可直接发送对应的 `.gdplugin` 文件。收件人用兼容的 GlassDesk 导入即可。插件包包含插件本身及其打包资源。便签正文和本机设置由各自的数据目录保存。

- 桌面便签可在 GlassDesk 1.8.5 或更新版本导入。新版的插件设置入口随 GlassDesk 1.8.7 提供。
- 奶娃回收站（桌宠）需要 GlassDesk 1.8.6 或更新版本，并需要随完整安装包或便携包提供的奶娃运行组件。
- 前台调度（测试版）需要 GlassDesk 1.8.7 或更新版本。窗口调度由 GlassDesk 宿主运行。

## 制作插件包

把 UTF-8 的 `manifest.json` 和一个插件文件压缩到 ZIP 根目录，然后把后缀改为 `.gdplugin`。

```json
{
  "formatVersion": 1,
  "id": "your-name.quick-tool",
  "name": "我的小工具",
  "version": "1.0.0",
  "type": "tool"
}
```

- `id` 长 3 到 64 个字符，以小写字母开头，可以包含小写字母、数字、点和连字符。点分隔的每段都须有内容。新版沿用同一个标识。
- `name` 最多 80 个字符，是用户看到的名称。`version` 使用三段数字，例如 `1.0.0`。
- `type: "tool"` 打包可单独运行的 Windows `tool.exe`。插件包和解包后的程序各最多 32 MB。插件在用户点击「运行」时从设置页打开，使用当前用户权限。备份保存插件包，工具自行写入的应用数据由工具管理。
- `type: "launcher-rules"` 打包 `rules.json`，可从 [示例清单](examples/launcher-rules/manifest.json) 和 [示例规则](examples/launcher-rules/rules.json) 开始。包最多 128 KB，每个 JSON 解包后最多 64 KB。
- 前台调度是由 GlassDesk 加载的官方插件。包内的 `stage-manager.json` 提供左缘触发延迟，窗口分组由宿主运行。
- `rules.json` 接收 1 到 256 条规则。`nameContains` 是应用显示名关键词，最多 100 个字符，忽略大小写。同一应用命中多条时使用第一条。分类可选 `folders`、`ppt`、`word`、`excel`、`text`、`pdf`、`images`、`media`、`archives`、`programs`、`websites` 或 `uncategorized`。

```powershell
Compress-Archive -LiteralPath ./manifest.json, ./tool.exe -DestinationPath ./my-tool.zip
Rename-Item -LiteralPath ./my-tool.zip -NewName my-tool.gdplugin
```
