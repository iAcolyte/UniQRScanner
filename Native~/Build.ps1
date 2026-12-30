param(
    [Parameter(Mandatory)][ValidateSet('Android', 'Windows')] [string]$Target,
    [Parameter(Mandatory)][string]$BuildRoot,
    [Parameter(Mandatory)][string]$AndroidPlayer,
    [switch]$BuildOnly,
    [string]$Zig
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$plugins = Join-Path $root 'Runtime/Plugins'
$build = [IO.Path]::GetFullPath((Join-Path $BuildRoot $Target))
$ndk = "$AndroidPlayer/NDK".Replace('\','/')
$llvm = "$ndk/toolchains/llvm/prebuilt/windows-x86_64/bin"
$cmake = "$AndroidPlayer/SDK/cmake/3.22.1/bin"
$argsList = @('-G','Ninja','-S',$PSScriptRoot,'-B',$build,'-DCMAKE_BUILD_TYPE=Release',"-DCMAKE_MAKE_PROGRAM=$cmake/ninja.exe")
if ($Target -eq 'Android') {
    $argsList += @("-DCMAKE_TOOLCHAIN_FILE=$ndk/build/cmake/android.toolchain.cmake",'-DANDROID_ABI=arm64-v8a','-DANDROID_PLATFORM=android-25','-DANDROID_STL=c++_static')
} else {
    $compiler=(Resolve-Path $Zig).Path.Replace('\','/')
    $argsList += @("-DCMAKE_CXX_COMPILER=$compiler;c++","-DCMAKE_C_COMPILER=$compiler;cc","-DCMAKE_AR=$llvm/llvm-ar.exe","-DCMAKE_RANLIB=$llvm/llvm-ranlib.exe",'-DCMAKE_CXX_FLAGS_RELEASE=-O2 -DNDEBUG')
}
& "$cmake/cmake.exe" @argsList
if ($LASTEXITCODE) {throw 'Configuration failed'}
& "$cmake/cmake.exe" --build $build -j 5
if ($LASTEXITCODE) {throw 'Compilation failed'}
if ($Target -eq 'Android') {
    & "$llvm/llvm-strip.exe" --strip-unneeded -o "$build/stripped.so" "$build/libUniQRNative.so"
    if ($LASTEXITCODE) {throw 'Strip failed'}
    if ($BuildOnly) {return}
    Copy-Item "$build/stripped.so" "$plugins/Android/arm64-v8a/libUniQRNative.so"
} else {
    if ($BuildOnly) {return}
    Copy-Item "$build/UniQRNative.dll" "$plugins/Windows/x86_64/UniQRNative.dll"
}
