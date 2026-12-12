@echo off
setlocal
pushd "%~dp0"
set "compiler=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%compiler%" (
  echo Windows x64 with .NET Framework 4.8 is required.
  exit /b 1
)
if not exist out mkdir out
set "flags=/nologo /platform:x64 /target:exe /optimize+ /debug- /warnaserror+"
"%compiler%" %flags% /out:out\AOT3-Streaming-Fix.exe Launcher.cs Profile.cs Session.cs
if errorlevel 1 exit /b 1
if /i "%~1"=="test" (
  "%compiler%" %flags% /main:Tests /out:out\Tests.exe Launcher.cs Profile.cs Session.cs Tests.cs
  if errorlevel 1 exit /b 1
  out\Tests.exe
  if errorlevel 1 exit /b 1
)
popd
exit /b 0
