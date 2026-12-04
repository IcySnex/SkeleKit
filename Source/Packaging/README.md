# SkeleKit

SkeleKit is a native, code-first UI framework for building iPhone and iPad apps with C# and UIKit. It provides view trees, layout, MVVM bindings, navigation, dependency injection, and application services without MAUI or XAML.

## Get started

Install the project template and create an app:

```shell
dotnet new install SkeleKit.Templates
dotnet new skelekit-ios --name MyApp
```

To add SkeleKit to an existing .NET for iOS project:

```shell
dotnet add package SkeleKit.iOS
```

SkeleKit requires the .NET 10 iOS workload with the iOS 27.1 SDK and Xcode 27.1. Projects consume it by targeting `net10.0-ios27.1` while deploying to iOS 15.5 or later.

- [Documentation](https://icysnex.github.io/SkeleKit/)
- [Getting started](https://icysnex.github.io/SkeleKit/getting-started/installation/using-template)
- [API reference](https://icysnex.github.io/SkeleKit/reference)
- [Source code](https://github.com/IcySnex/SkeleKit)

> SkeleKit is an early preview. APIs may change before version 1.0.
