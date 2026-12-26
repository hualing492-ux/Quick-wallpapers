# 第三方组件与许可

Quick-wallpapers 主程序使用 .NET Framework 4.7.2+ 自带的 WinForms、GDI+、WPF 基础程序集。
为了让所有受支持的 Windows 版本都能解码 WebP，发布 EXE 内嵌了下列第三方纯托管程序集
（以 gzip 压缩存放在 EXE 资源中，运行时会先在内存中解压，不会释放到系统目录）：

| 组件 | 版本 | 用途 | 许可 | 项目地址 |
| --- | --- | --- | --- | --- |
| SixLabors.ImageSharp | 2.1.11 | WebP 解码及转码（JPG/PNG） | Apache-2.0 | https://github.com/SixLabors/ImageSharp |
| System.Buffers | 4.5.1 | ImageSharp 运行时依赖 | MIT | https://github.com/dotnet/runtime |
| System.Memory | 4.5.4 | ImageSharp 运行时依赖 | MIT | https://github.com/dotnet/runtime |
| System.Numerics.Vectors | 4.5.0 | ImageSharp 运行时依赖 | MIT | https://github.com/dotnet/runtime |
| System.Runtime.CompilerServices.Unsafe | 5.0.0 | ImageSharp 运行时依赖 | MIT | https://github.com/dotnet/runtime |
| System.Text.Encoding.CodePages | 5.0.0 | ImageSharp 运行时依赖 | MIT | https://github.com/dotnet/runtime |

ImageSharp 的版权归 Six Labors and contributors 所有，许可为 Apache License 2.0。
对应的许可全文和 .NET 组件随包许可文本位于 `third_party/licenses/`。
ImageSharp 2.1.11 的许可文本取自其 GitHub 仓库 `v2.1.11` 标签。

本项目自身的源代码与文档使用 MIT License，见根目录 `LICENSE`。

> 说明：这些第三方组件只参与图片解码和 WebP 转码，不参与网络通信或账号、遥测功能。
> 主程序没有引入任何遥测、自动更新或联网 SDK。
