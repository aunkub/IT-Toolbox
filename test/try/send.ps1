# container: ส่งไฟล์และโฟลเดอร์ไป 60 ที่อยู่ (เครื่องเดียวกันคนละโฟลเดอร์) ปนกับเครื่องที่ปิด 10
param($Net, $User)
[Console]::OutputEncoding = [Text.Encoding]::UTF8; $null = [Reflection.Assembly]::LoadFrom('C:\w\ITToolbox.exe'); $null = [Reflection.Assembly]::LoadFrom('C:\w\many.dll'); [Many]::Net = $Net
$b = [Many]::Send(60, 10, 'C:\w\big.dat', $User, $env:PW); "status bad=$b"; exit $b
