param($Net, $User)
[Console]::OutputEncoding = [Text.Encoding]::UTF8; $null = [Reflection.Assembly]::LoadFrom('C:\w\ITToolbox.exe'); $null = [Reflection.Assembly]::LoadFrom('C:\w\many.dll'); [Many]::Net = $Net
foreach ($k in 4, 16, 4, 16, 1) { [Many]::Connect(60, $k, $User, $env:PW); net use * /delete /y 2>&1 | Out-Null; [ITToolbox.Target].GetField('Opened', [Reflection.BindingFlags]'NonPublic,Static').GetValue($null).Clear() }
[Many]::Wrong(40, ($User -replace 'labadmin', 'many')); exit 0
