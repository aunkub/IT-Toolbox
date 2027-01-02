#!/bin/bash
# โดเมนจริงในเครื่องเดียว: dc = Server 2022 (Domain Controller, เครื่องผู้ดูแล), pc = Windows 10 LTSC (สมาชิกโดเมน ไม่มีอินเทอร์เน็ตตอนรับอัปเดต)
w=/mnt; sudo mkdir -p /mnt/x; [ "$(df --output=avail / | tail -1)" -gt "$(df --output=avail /mnt | tail -1)" ] && w=$HOME
sudo mkdir -p $w/{dc,pc,old,ask,srv,sh,lab} out; sudo chmod 777 $w/{dc,pc,old,ask,srv,sh,lab}; df -h $w | cat; free -g
sudo apt-get install -yq nsis >/dev/null; makensis -V1 -DV=1.0.0 -DOUT=$PWD/ittb-app.exe test/app.nsi
all=${*:-dc pc}
run() { # ชื่อ รุ่น ram cpu อีกฝั่ง mac
  cp -r test/try/lab oem-$1; echo $1 > oem-$1/role.txt; cp dist/ITToolbox-Setup-*.exe oem-$1/setup.exe; cp ittb-app.exe oem-$1/; cp src/bin/Release/net472/ITToolbox.exe oem-$1/; mkdir oem-$1/test; cp test/*.ps1 oem-$1/test/
  sudo docker run -d --name $1 -e VERSION=$2 -e RAM_SIZE=$3 -e CPU_CORES=$4 -e DISK_SIZE=64G -e WIDTH=1600 -e HEIGHT=900 -e "ARGUMENTS=-netdev stream,id=lab,server=$5,addr.type=unix,addr.path=/lab/$7.sock -device e1000e,netdev=lab,mac=52:54:00:77:00:0$6" \
    --device=/dev/kvm --device=/dev/net/tun --cap-add NET_ADMIN -v $w/$1:/storage -v $w/sh:/shared -v $w/lab:/lab -v $PWD/oem-$1:/oem dockurr/windows >/dev/null
}
case "$all" in 'dc pc') run dc 2022 5G 4 on 1 dc; for i in $(seq 120); do sudo test -S $w/lab/dc.sock && break; sleep 10; done; sleep 5; run pc ${PC:-2019} 6G 4 off 2 dc;; ask*) run ask ${all#ask } 10G 4 on 3 ask; all=ask;; old) run old 2016 10G 4 on 3 old;; srv) run srv 2019 10G 4 on 3 srv;; esac
[ "$all" = 'dc pc' ] && ( for k in $(seq 3000); do sleep 4; grep -q 'cut the pc now' $w/sh/log-dc.txt 2>/dev/null && { sleep 6; sudo docker pause pc; echo "host $(date +%T) pc paused"; sleep 150; sudo docker unpause pc; echo "host $(date +%T) pc back"; break; }; done ) &
declare -A seen; for i in $(seq 800); do sleep 15
  for r in $all; do f=$w/sh/log-$r.txt; n=$(cat $f 2>/dev/null | wc -l); s=${seen[$r]:-0}; [ "$n" -gt "$s" ] && { sed -n "$((s+1)),${n}p" $f | tr -d '\r' | sed "s/^/$r /"; seen[$r]=$n; }; done
  [ -e $w/sh/done ] && break
  [ "$all" = 'dc pc' ] && { c=$(stat -c %Y $w/sh/log-pc.txt 2>/dev/null); [ -n "$c" ] && [ -e $w/sh/pc-ready ] && [ $(($(date +%s) - c)) -gt 1500 ] && { echo "host $(date +%T) STUCK: pc silent for 25 minutes, reset on the same disk"; sudo docker exec pc sh -c 'echo screendump /lab/stuck.ppm | nc -q 1 -w 2 -U "$(find / -name monitor.sock -type s 2>/dev/null | head -1)"; sleep 3; echo system_reset | nc -q 1 -w 2 -U "$(find / -name monitor.sock -type s 2>/dev/null | head -1)"' >/dev/null 2>&1; sudo mv $w/lab/stuck.ppm out/pc-stuck-$(date +%H%M).ppm; sudo touch $w/sh/log-pc.txt; }; }
  [ $((i % 20)) = 0 ] && for r in $all; do echo "host $(date +%T) $r $(sudo docker logs --tail 1 $r 2>&1 | tr '\r' '\n' | tail -1 | cut -c1-120) | $(df -h $w | tail -1)"; [ "$(sudo docker inspect -f '{{.State.Running}}' $r)" = true ] || { sudo docker logs $r 2>&1 | tail -30; break 2; }; sudo docker exec $r sh -c 'echo "screendump /lab/shot.ppm" | nc -q 1 -w 2 -U "$(find / -name monitor.sock -type s 2>/dev/null | head -1)"' >/dev/null 2>&1; sudo mv $w/lab/shot.ppm out/$r-$(date +%H%M).ppm 2>/dev/null; done
done
sudo docker logs pc 2>&1 | tr '\r' '\n' | grep -v '%' | head -40 | sed 's/^/pclog /'
ls -la $w/sh; mkdir -p out; cp -r $w/sh/out-* out/ 2>/dev/null; [ -e $w/sh/done ] && ! grep -q ' FAIL' $w/sh/log-*.txt
