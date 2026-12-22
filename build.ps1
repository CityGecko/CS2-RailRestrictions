# Builds Rail Restrictions and deploys it to the local Mods folder.
# The toolchain's ModPostProcessor targets .NET 6; DOTNET_ROLL_FORWARD lets it run on a newer runtime
# when .NET 6 is not installed. Only set for this build process.
# While the game is running, the deploy would delete RailRestrictions.dll from the Mods folder (the game
# locks the Burst DLL, the copy step stops half way). Then only the C# code is compiled, nothing deployed.
$env:DOTNET_ROLL_FORWARD = 'Major'
$project = "$PSScriptRoot\RailRestrictions\RailRestrictions.csproj"
if (Get-Process -Name Cities2 -ErrorAction SilentlyContinue) {
    Write-Warning "Cities: Skylines II is running: compiling only, NOT deploying. Close the game and run again to deploy."
    dotnet msbuild $project -t:Compile -p:Configuration=Release -v:m @args
    exit $LASTEXITCODE
}
dotnet build $project -c Release @args
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# UI module (window): built with webpack into the same Mods folder (RailRestrictions.mjs + .css).
# After the C# deploy, which may replace the folder contents. Needs "npm install" once in UI\.
$ui = "$PSScriptRoot\UI"
if (Test-Path "$ui\node_modules") {
    Push-Location $ui
    npm run build
    $code = $LASTEXITCODE
    Pop-Location
    exit $code
}
Write-Warning "UI module not built: run 'npm install' in $ui once."
