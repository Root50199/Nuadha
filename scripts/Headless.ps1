param([string]$SwitchId,[string]$Image,[string]$Parser,[string]$Database,[string]$Digest,[string]$GameData,[switch]$Lab)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$name=if($Lab){'Nuadha-Debian-Lab'}else{'Nuadha-Capture'}
$base=Join-Path (Get-VMHost).VirtualHardDiskPath $name
$disk=Join-Path $base 'Debian.vhdx'
$seed=Join-Path $base 'Seed.vhdx'
$key=Join-Path $env:USERPROFILE ".ssh\$name"
$default=Get-VMSwitch -Name 'Default Switch'
$sw=Get-VMSwitch -Id ([guid]$SwitchId)
if($Lab){if($sw.Name -ne 'Nuadha-Test-Only' -or $sw.SwitchType -ne 'Private'){throw 'Expected isolated test switch'}}
elseif($sw.SwitchType -ne 'External'){throw 'Select an external switch for the game connection.'}
function Address {
 $nic=Get-VMNetworkAdapter -VMName $name -Name Management
 $ip=$nic.IPAddresses | Where-Object {$_ -match '^\d+\.' -and $_ -notlike '169.254.*'} | Select-Object -First 1
 if(!$ip){
  $ip=Get-NetNeighbor -AddressFamily IPv4 -InterfaceAlias 'vEthernet (Default Switch)' -ErrorAction SilentlyContinue | Where-Object {($_.LinkLayerAddress -replace '-','') -eq $nic.MacAddress -and $_.State -ne 'Unreachable'} | Select-Object -First 1 -ExpandProperty IPAddress
 }
 if($ip){return $ip}
}
$vm=Get-VM | Where-Object Name -eq $name
if($vm){
 if($vm.Notes -ne 'Nuadha headless Debian v1' -or !(Test-Path $key) -or (Get-VMHardDiskDrive -VMName $name).Path -notcontains $disk){throw "$name already exists. No settings changed. Use the existing viewer or choose another VM."}
 if((Get-VMNetworkAdapter -VMName $name -Name Monitor).SwitchId -ne $sw.Id){throw 'The existing VM uses another monitoring switch. Select that switch or review it in Hyper-V Manager.'}
 if($vm.State -eq 'Off'){Start-VM -VM $vm}
}else{
 if((Test-Path $base) -or (Test-Path $key) -or (Test-Path "$key.pub")){throw "Existing files found at $base or $key. Review them before creating a new VM."}
 $ssh=Join-Path $env:SystemRoot 'System32\OpenSSH\ssh-keygen.exe'
 if(!(Test-Path $ssh)){throw 'Install OpenSSH Client in Windows Optional features and retry.'}
 if((Get-FileHash $Image -Algorithm SHA512).Hash -ne 'c7cb2190d19945ccc8f2d7ac4714298ac30cc34ed09e73b3aa3b8caa51ea96079c05c4ef52aa183855d93cc186bfc28905c0ed2354d895d805ca542bc15fc904'){throw 'Debian image verification failed.'}
 if($Digest -notmatch '^[a-f0-9]{64}$' -or (Get-FileHash $Database).Hash -ne $Digest -or (Get-FileHash $Parser).Hash -ne '@LINUX_DIGEST@'){throw 'Airgetlam or database verification failed.'}
 $null=New-Item $base -ItemType Directory
 $raw=Join-Path $base 'Import.vhd'
 # Append a fixed VHD footer to a private copy. Hyper-V converts it to sparse VHDX.
 Copy-Item -LiteralPath $Image -Destination $raw
 $size=(Get-Item $raw).Length
 $buf=[byte[]]::new(512)
 function Field([int]$offset,[byte[]]$bytes){$bytes.CopyTo($buf,$offset)}
 function IntField([int]$offset,[long]$value){Field $offset ([BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]$value)))}
 Field 0 ([Text.Encoding]::ASCII.GetBytes('conectix'))
 IntField 8 2
 IntField 12 65536
 Field 16 ([BitConverter]::GetBytes([long]-1))
 IntField 24 ([long]([datetime]::UtcNow-[datetime]'2000-01-01').TotalSeconds)
 Field 28 ([Text.Encoding]::ASCII.GetBytes('Nuad'))
 IntField 32 65536
 Field 36 ([Text.Encoding]::ASCII.GetBytes('Wi2k'))
 foreach($i in 40,48){Field $i ([BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([long]$size)))}
 IntField 56 (([math]::Floor($size/512/16/63)*65536)+16*256+63)
 IntField 60 2
 Field 68 ([guid]::NewGuid().ToByteArray())
 IntField 64 (-bnot [int](($buf | Measure-Object -Sum).Sum))
 $stream=[IO.File]::OpenWrite($raw)
 try{$stream.Position=$size;$stream.Write($buf,0,512)}finally{$stream.Dispose()}
 Convert-VHD -Path $raw -DestinationPath $disk -VHDType Dynamic
 Resize-VHD -Path $disk -SizeBytes 64GB
 Remove-Item -LiteralPath $raw
 if(!(Test-Path (Split-Path $key))){$null=New-Item (Split-Path $key) -ItemType Directory}
 & $ssh -q -t ed25519 -N '""' -C nuadha -f $key
 if($LASTEXITCODE){throw 'Could not create the SSH key.'}
 $pub=(Get-Content -LiteralPath "$key.pub" -Raw).Trim()
 $mac='02'+[guid]::NewGuid().ToString('N').Substring(0,10)
 $mgmt='02'+[guid]::NewGuid().ToString('N').Substring(0,10)
 $monitor=($mac -replace '(..)(?!$)','$1:')
 $config=@'
#cloud-config
hostname: nuadha-capture
ssh_pwauth: false
disable_root: true
users:
  - name: nuadha
    shell: /bin/bash
    lock_passwd: true
    sudo: ALL=(ALL) NOPASSWD:ALL
    ssh_authorized_keys:
      - @KEY@
write_files:
  - path: /etc/systemd/system/airgetlam.service
    content: |
      [Unit]
      After=network-online.target
      Wants=network-online.target
      [Service]
      User=airgetlam
      WorkingDirectory=/var/lib/airgetlam
      Environment=HOME=/var/lib/airgetlam
      Environment=GOMEMLIMIT=1536MiB
      AmbientCapabilities=CAP_NET_RAW
      CapabilityBoundingSet=CAP_NET_RAW
      NoNewPrivileges=true
      ProtectSystem=strict
      ReadWritePaths=/var/lib/airgetlam
      PrivateTmp=true
      ExecStartPre=/usr/local/sbin/nuadha-options
      ExecStart=/opt/airgetlam/airgetlam serve -bind 0.0.0.0 -port 8317 -api-port 0 -database /var/lib/airgetlam/me.sqlite -general-database /var/lib/airgetlam/general.sqlite @DATA@ -auction-timezone America/Los_Angeles
      ExecStartPost=/usr/local/sbin/nuadha-start
      Restart=always
      RestartSec=5
      [Install]
      WantedBy=multi-user.target
  - path: /usr/local/sbin/nuadha-start
    permissions: '0755'
    content: |
      #!/usr/bin/python3
      import json,time,urllib.request
      for i in range(45):
          try:
              with urllib.request.urlopen('http://127.0.0.1:8317/api/v2/connection',timeout=5) as response:
                  if json.load(response)['running']: break
              with urllib.request.urlopen('http://127.0.0.1:8317/api/v2/capture',data=b'',timeout=5): break
          except OSError: time.sleep(1)
  - path: /usr/local/sbin/nuadha-monitor
    permissions: '0755'
    content: |
      #!/bin/sh
      set -eu
      for path in /sys/class/net/*; do
        if [ "$(cat "$path/address")" = '@MAC@' ]; then
          dev=$(basename "$path")
          ip link set "$dev" up
          exit 0
        fi
      done
      exit 1
  - path: /usr/local/sbin/nuadha-options
    permissions: '0755'
    content: |
      #!/bin/sh
      set -eu
      for path in /sys/class/net/*; do
        if [ "$(cat "$path/address")" = '@MAC@' ]; then
          dev=$(basename "$path")
          file=/var/lib/airgetlam/.config/Airgetlam/capture-options.json
          if [ ! -s "$file" ]; then
            printf '{"device":"%s","mudfish_auto":true}\n' "$dev" > "$file"
          fi
          exit 0
        fi
      done
      exit 1
  - path: /etc/systemd/system/nuadha-monitor.service
    content: |
      [Unit]
      After=network-online.target
      Before=airgetlam.service
      [Service]
      Type=oneshot
      ExecStart=/usr/local/sbin/nuadha-monitor
      [Install]
      WantedBy=multi-user.target
runcmd:
  - |
    set -eu
    useradd --system --user-group --home-dir /var/lib/airgetlam --shell /usr/sbin/nologin airgetlam
    install -d -m 700 -o airgetlam -g airgetlam /var/lib/airgetlam
    install -d -o airgetlam -g airgetlam /var/lib/airgetlam/.config /var/lib/airgetlam/.config/Airgetlam
    mkdir -p /mnt/nuadha
    mount -o ro,nosuid,nodev,noexec -L CIDATA /mnt/nuadha
    cd /mnt/nuadha
    sha256sum -c checksums
    install -d -m 755 /opt/airgetlam
    install -m 755 parser /opt/airgetlam/airgetlam
    install -m 644 updater /opt/airgetlam/update.py
    install -m 600 -o airgetlam -g airgetlam database /var/lib/airgetlam/general.sqlite
    if [ -f game.zip ]; then
      install -d -m 755 /opt/nuadha
      python3 -m zipfile -e game.zip /opt/nuadha
    fi
    cd /
    umount /mnt/nuadha
    systemctl daemon-reload
    systemctl enable --now nuadha-monitor.service airgetlam.service
'@
 $dataFlag=if($GameData){'-data /opt/nuadha'}else{''}
 $config=$config.Replace('@DATA@',$dataFlag)
 $null=New-VHD -Path $seed -SizeBytes 1GB -Dynamic
 try{
  $d=Mount-VHD -Path $seed -PassThru | Get-Disk
  if($d.PartitionStyle -ne 'RAW' -or $d.IsBoot -or $d.IsSystem -or $d.Size -ne 1GB -or $d.Number -ne (Get-VHD -Path $seed).DiskNumber){throw 'Unexpected seed disk.'}
  $null=Initialize-Disk -InputObject $d -PartitionStyle MBR
  $part=New-Partition -DiskNumber $d.Number -UseMaximumSize -AssignDriveLetter
  $null=Format-Volume -Partition $part -FileSystem FAT32 -NewFileSystemLabel CIDATA -Confirm:$false
  if(!$part.DriveLetter){throw 'Missing seed volume.'}
  $dir=$part.DriveLetter+':\'
  [IO.File]::WriteAllBytes($dir+'updater',[Convert]::FromBase64String('@UPDATE@'))
  [IO.File]::WriteAllText($dir+'user-data',$config.Replace('@KEY@',$pub).Replace('@MAC@',$monitor).Replace([string][char]13,''))
  [IO.File]::WriteAllText($dir+'meta-data','instance-id: nuadha-'+[guid]::NewGuid().ToString('N')+[char]10+'local-hostname: nuadha-capture'+[char]10)
  [IO.File]::WriteAllText($dir+'checksums',(Get-FileHash $Parser).Hash+'  parser'+[char]10+$Digest+'  database'+[char]10)
  $net=@'
version: 2
ethernets:
  mgmt0:
    match:
      macaddress: "@MGMT@"
    set-name: mgmt0
    dhcp4: true
  monitor0:
    match:
      macaddress: "@MON@"
    set-name: monitor0
    dhcp4: false
    dhcp6: false
    accept-ra: false
    link-local: []
    optional: true
'@
  $net=$net.Replace('@MGMT@',($mgmt -replace '(..)(?!$)','$1:')).Replace('@MON@',$monitor).Replace([string][char]13,'')+[char]10
  [IO.File]::WriteAllText($dir+'network-config',$net)
  Copy-Item -LiteralPath $Parser -Destination ($dir+'parser')
  if($GameData){Copy-Item -LiteralPath $GameData -Destination ($dir+'game.zip')}
  Copy-Item -LiteralPath $Database -Destination ($dir+'database')
 }finally{Dismount-VHD -Path $seed}
 $vm=New-VM -Name $name -Generation 2 -MemoryStartupBytes 2GB -VHDPath $disk -SwitchName $default.Name
 Set-VMMemory -VM $vm -DynamicMemoryEnabled $true -MinimumBytes 1GB -StartupBytes 2GB -MaximumBytes 4GB
 Set-VM -VM $vm -ProcessorCount 2 -AutomaticStartAction Start -AutomaticStopAction ShutDown -AutomaticCheckpointsEnabled $false -Notes 'Nuadha headless Debian v1'
 Set-VMFirmware -VMName $name -EnableSecureBoot On -SecureBootTemplate MicrosoftUEFICertificateAuthority
 Get-VMNetworkAdapter -VMName $name | Rename-VMNetworkAdapter -NewName Management
 Set-VMNetworkAdapter -VMName $name -Name Management -StaticMacAddress $mgmt
 Add-VMNetworkAdapter -VMName $name -Name Monitor -SwitchName $sw.Name -StaticMacAddress $mac
 Set-VMNetworkAdapter -VMName $name -Name Monitor -PortMirroring Destination
 Add-VMHardDiskDrive -VMName $name -Path $seed
 Start-VM -VM $vm
}
for($i=0;$i -lt 145;$i++){
 $ip=Address
 if($ip){
  try{
   $url='http://'+$ip+':8317'
   $state=Invoke-RestMethod -Uri ($url+'/api/v2/connection') -TimeoutSec 3 -MaximumRedirection 0
   if($state.running){$url;return}
  }catch{}
 }
 Start-Sleep -Seconds 2
}
throw "Check $name in Hyper-V Manager. Viewer not ready at $ip. Retry after first boot. SSH key: $key"
