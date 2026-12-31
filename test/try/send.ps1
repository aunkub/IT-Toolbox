param($Net, $User, $Round)
[Console]::OutputEncoding = [Text.Encoding]::UTF8; $null = [Reflection.Assembly]::LoadFrom('C:\w\ITToolbox.exe'); $null = [Reflection.Assembly]::LoadFrom('C:\w\many.dll'); [Many]::Net = $Net
$b = [Many]::Send(60, 10, 'C:\w\big.dat', $User, $env:PW); "status round $Round bad=$b"; exit $b
