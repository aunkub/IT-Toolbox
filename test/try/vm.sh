#!/bin/bash
echo ${2:-both} > test/try/oem/way.txt
df -h / /mnt | cat; ls -l /dev/kvm; sudo mkdir -p /mnt/st /mnt/sh; sudo chmod 777 /mnt/st /mnt/sh
w=/mnt; [ "$(df --output=avail / | tail -1)" -gt "$(df --output=avail /mnt | tail -1)" ] && { w=$HOME; mkdir -p ~/st ~/sh; chmod 777 ~/sh; }
sudo docker run -d --name win -e VERSION=$1 -e RAM_SIZE=10G -e CPU_CORES=4 -e DISK_SIZE=90G $([ "$2" = up ] && echo "-e TPM=Y -e BOOT_MODE=windows_secure") --device=/dev/kvm --device=/dev/net/tun --cap-add NET_ADMIN -v $w/st:/storage -v $w/sh:/shared -v $PWD/test/try/oem:/oem dockurr/windows >/dev/null
seen=0; for i in $(seq 900); do sleep 15; f=$w/sh/log.txt; n=$(cat $f 2>/dev/null | wc -l); [ "$n" -gt "$seen" ] && { sed -n "$((seen+1)),${n}p" $f | tr -d '\r'; seen=$n; }; [ -e $w/sh/done ] && break; [ $((i % 20)) = 0 ] && { mkdir -p out; sudo docker exec win sh -c 'echo "screendump /shared/shot.ppm" | nc -q 1 -w 2 -U "$(find / -name monitor.sock -type s 2>/dev/null | head -1)"' >/dev/null 2>&1; sudo mv $w/sh/shot.ppm out/$(date +%H%M).ppm 2>/dev/null; echo "host $(date +%T) $(sudo docker logs --tail 1 win 2>&1 | tr '\r' '\n' | tail -1 | cut -c1-150) | $(df -h $w | tail -1)"; [ "$(sudo docker inspect -f '{{.State.Running}}' win)" = true ] || { sudo docker logs win 2>&1 | tail -30; exit 1; }; }; done
ls -la $w/sh; [ -e $w/sh/done ]
