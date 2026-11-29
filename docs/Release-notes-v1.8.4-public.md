# GlassDesk 1.8.4 完整功能源码

本次同步 GlassDesk 1.8.4 发布版的产品实现和回归测试。仓库沿用现有分范围许可和第三方声明。

## 更新

- Dock、信息栏和台前调度侧栏会避让所有与其重叠的可见窗口。遮挡窗口失焦后仍会保持避让，最后一个遮挡窗口移开、最小化或关闭后恢复显示。
- 修复 Windows 手写输入画布和拖窗辅助层导致信息栏误收起的问题。窗口实际拖到信息栏上时才会触发遮挡避让。
- Windows 截图工具的选区和 NVIDIA App 的录制覆盖层会保留 Dock、信息栏和台前调度侧栏原有的显示状态。
- 修复透明手写画布和全透明工具窗口拦住选窗的问题。窗口置顶和台前调度可识别这些透明层下方的应用窗口。
- 从 1.8.2 升级的用户也可在「设置 → Dock」开启回收站。拖入文件或文件夹可移到 Windows 回收站，单击可打开回收站，右键可在确认后清空。

打包配置包含奶蛙运行组件。动画与声音素材由用户从官方 ZIP 导入。

[源码发布](https://github.com/everlosttime/glassdesk-open-source/releases/tag/v1.8.4) · [软件发布](https://github.com/everlosttime/glassdesk-updates/releases/tag/v1.8.4)
