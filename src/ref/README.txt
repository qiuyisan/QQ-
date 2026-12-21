Compile-time WinRT reference metadata
=====================================

These three files are unmodified reference metadata from the NuGet package
Microsoft.Windows.SDK.Contracts version 10.0.26100.9457:

  Windows.WinMD
  Windows.Foundation.FoundationContract.winmd
  Windows.Foundation.UniversalApiContract.winmd

Package page: https://www.nuget.org/packages/Microsoft.Windows.SDK.Contracts
License information: https://aka.ms/WinSDKLicenseURL

They are needed only by csc.exe at build time so the C# compiler can resolve
the Windows.UI.Notifications.Management.UserNotificationListener types.
No Microsoft binaries are copied into the published app folder; the produced
QQLightNotify.exe calls the Windows operating system's own WinRT API.
