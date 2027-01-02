#!/bin/bash
# green = every step passed and the machine never had to be reset
echo ${2:-both} > test/try/oem/way.txt
df -h / /mnt | cat; ls -l /dev/kvm; sudo mkdir -p /mnt/st /mnt/sh; sudo chmod 777 /mnt/st /mnt/sh
w=/mnt; [ "$(df --output=avail / | tail -1)" -gt "$(df --output=avail /mnt | tail -1)" ] && { w=$HOME; mkdir -p ~/st ~/sh; chmod 777 ~/sh; }
sudo docker run -d --name win -e VERSION=$1 -e RAM_SIZE=10G -e CPU_CORES=4 -e DISK_SIZE=90G ${HV:+-e HV=$HV} $([[ $2 = up || $2 = wu || $2 = msu || $1 = 11 ]] && echo "-e TPM=Y -e BOOT_MODE=windows_secure") --device=/dev/kvm --device=/dev/net/tun --cap-add NET_ADMIN -v $w/st:/storage -v $w/sh:/shared -v $PWD/test/try/oem:/oem dockurr/windows >/dev/null
grep -m1 'model name' /proc/cpuinfo; mkdir -p out; f=$w/sh/log.txt; seen=0; quiet=0; resets=0
ask() { sudo docker exec win sh -c "echo '$1' | nc -q 1 -w 2 -U \"\$(find / -name monitor.sock -type s 2>/dev/null | head -1)\"" 2>/dev/null | tr -d '\r'; }
shot() { ask 'screendump /shared/shot.ppm' >/dev/null; sudo mv $w/sh/shot.ppm out/$1.ppm 2>/dev/null; }
hung() { # what the machine is doing while it hangs: cpu, disk, and its own logs read from the disk
  shot hung$resets; for k in 1 2 3; do ask 'info registers -a' | grep -a 'CPU#\|RIP=\|HLT=' | cut -c1-120 | sed "s/^/hung cpu $k: /"; ask 'info blockstats' | grep -a 'rd_bytes' | cut -c1-200 | sed "s/^/hung disk $k: /"; sleep 20; done; ask 'info status' | grep -a 'VM status'
  sudo modprobe ntfs3 2>/dev/null; l=$(sudo losetup -rPf --show $(ls $w/st/*.img $w/st/*/*.img 2>/dev/null | head -1)); sudo mkdir -p /mnt/win
  for p in ${l}p*; do sudo mount -t ntfs3 -o ro,force $p /mnt/win 2>/dev/null || sudo ntfs-3g -o ro,force $p /mnt/win 2>/dev/null || continue; if [ -d /mnt/win/Windows ]; then d=out/hung$resets; mkdir -p $d; sudo sh -c "cp /mnt/win/Windows/Logs/CBS/CBS.log /mnt/win/Windows/System32/winevt/Logs/Setup.evtx /mnt/win/Windows/System32/winevt/Logs/System.evtx /mnt/win/Windows/WinSxS/pending.xml* $d/"; sudo chmod -R a+r $d; ls -la $d; tail -3 $d/CBS.log | cut -c1-250; fi; sudo umount /mnt/win; done; sudo losetup -d $l
}
[[ $2 = hang-* ]] && max=9 || max=3; for i in $(seq 1120); do sleep 15; n=$(cat $f 2>/dev/null | wc -l); [ "$n" -lt "$seen" ] && { sleep 5; n=$(cat $f 2>/dev/null | wc -l); } # the share can be unreadable for a moment
  [ "$n" -lt "$seen" ] && { echo "host $(date +%T) NEW LOG: Windows was installed again"; seen=0; resets=$((resets+1)); }
  [ "$n" -gt "$seen" ] && { sed -n "$((seen+1)),${n}p" $f | tr -d '\r'; seen=$n; quiet=0; }; quiet=$((quiet+1))
  limit=240; tail -1 $f 2>/dev/null | grep -q 'restarting for phase\|way hang-.* phase [1-9]' && { limit=120; [[ $2 = hang-* ]] && ! tail -1 $f | grep -q 'phase 1.\?$' && limit=60; [ $quiet -gt 0 ] && [ $((quiet % 20)) = 0 ] && { shot slow-$(date +%H%M); echo "host $(date +%T) SLOW: restart takes more than $((quiet/4)) minutes, picture slow-$(date +%H%M)"; }; }
  [ $quiet -ge $limit ] && { resets=$((resets+1)); echo "host $(date +%T) STUCK: nothing for $((limit/4)) minutes"; [ $resets -gt $max ] && { echo "STUCK: it does not start after $max resets"; break; }; hung; ask system_reset >/dev/null; echo "host $(date +%T) STUCK: machine reset (same disk), number $resets"; quiet=0; }
  [ -e $w/sh/done ] && break
  [ $i = 40 ] && sudo docker exec win sh -c 'for p in /proc/[0-9]*; do c=$(tr "\0" " " < $p/cmdline 2>/dev/null); case "$c" in *qemu-system*) echo "$c";; esac; done' | grep -o -- '-cpu [^ ]*\|-smp [^ ]*\|-machine [^ ]*\|-rtc [^ ]*\|-global [^ ]*' | sort -u | sed 's/^/qemu /'
  [ $((i % 20)) = 0 ] && { shot $(date +%H%M); echo "host $(date +%T) $(sudo docker logs --tail 1 win 2>&1 | tr '\r' '\n' | tail -1 | cut -c1-150) | $(df -h $w | tail -1)"; [ "$(sudo docker inspect -f '{{.State.Running}}' win)" = true ] || { sudo docker logs win 2>&1 | tail -30; exit 1; }; }; done
ls -la $w/sh; [ -e $w/sh/done ] && [ $resets = 0 ] && ! grep -q ' FAIL\| STOP' $f || { echo "STUCK or FAIL: resets $resets"; exit 1; }
