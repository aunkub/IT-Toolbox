#!/bin/sh
set -e
ca= # ใบรับรองของ proxy ถ้ามี (ใช้เฉพาะตอนสร้าง)
if [ -s /run/secrets/ca ]; then ca=/tmp/ca.crt; install -m 644 /run/secrets/ca $ca; export CURL_CA_BUNDLE=$ca SSL_CERT_FILE=$ca; fi
if command -v apt-get >/dev/null; then
  export DEBIAN_FRONTEND=noninteractive
  if [ $ca ]; then echo "Acquire::https::CaInfo \"$ca\";" > /etc/apt/apt.conf.d/99ca; sed -i "s,http://,https://," /etc/apt/sources.list.d/*.sources; fi
  apt-get update -q
  apt-get install -yq --no-install-recommends systemd systemd-sysv dbus openssh-server sudo iproute2 iptables ufw util-linux procps findutils pciutils kmod cron nano
  rm -f /etc/apt/apt.conf.d/99ca; g=sudo
else
  dnf -yq --setopt=install_weak_deps=0 install systemd openssh-server sudo iproute iptables-nft firewalld util-linux procps-ng findutils pciutils kmod passwd cronie nano rpm-build createrepo_c
  systemctl enable firewalld; g=wheel
fi
useradd -m -s /bin/bash -G $g tester; useradd -m -s /bin/bash plain; echo "tester:$1" | chpasswd; echo "plain:$1" | chpasswd
systemctl enable ssh 2>/dev/null || systemctl enable sshd
systemctl disable ssh.socket 2>/dev/null || true
printf '[Unit]\nDescription=ITTB failing demo\n[Service]\nType=oneshot\nExecStart=/bin/false\n[Install]\nWantedBy=multi-user.target\n' > /etc/systemd/system/ittb-fail.service
systemctl enable ittb-fail
mkdir -p "/srv/lab/sub dir/ลึก"; head -c 30000000 /dev/zero > /srv/lab/big.bin; head -c 9000000 /dev/zero > "/srv/lab/sub dir/ลึก/ไฟล์ ไทย.bin"
mkdir -p /var/log/journal
printf '[boot]\nsystemd=true\n[automount]\nenabled=false\n[interop]\nenabled=false\n' > /etc/wsl.conf # ใช้เมื่อเปิดด้วย WSL2 บน GitHub
# คลังแพ็กเกจในเครื่อง: ittb-demo 1.0 ติดตั้งอยู่ และมี 2.0 ให้อัปเดต จึงทดสอบอัปเกรด/ย้อนได้โดยไม่พึ่งอินเทอร์เน็ต
mkdir -p /srv/repo; cd /srv/repo
for v in 1.0 2.0; do
  if command -v dpkg-deb >/dev/null; then
    d=$(mktemp -d); mkdir -p $d/DEBIAN $d/usr/share/ittb-demo; echo $v > $d/usr/share/ittb-demo/version; chmod 755 $d
    printf 'Package: ittb-demo\nVersion: %s\nArchitecture: all\nMaintainer: ITTB <ittb@example.com>\nHomepage: https://example.com/ittb\nDescription: Demo package for tests\n Second line of the description.\n' $v > $d/DEBIAN/control
    dpkg-deb -b $d ittb-demo_${v}_all.deb >/dev/null
  else
    printf 'Name: ittb-demo\nVersion: %s\nRelease: 1\nSummary: Demo package for tests\nLicense: MIT\nURL: https://example.com/ittb\nBuildArch: noarch\n%%description\nSecond line of the description.\n%%install\nmkdir -p %%{buildroot}/usr/share/ittb-demo; echo %s > %%{buildroot}/usr/share/ittb-demo/version\n%%files\n/usr/share/ittb-demo\n' $v $v > /tmp/d.spec
    rpmbuild -bb --define "_rpmdir /srv/repo" /tmp/d.spec >/dev/null 2>&1; find . -name '*.rpm' -exec mv -n {} . \; 2>/dev/null
  fi
done
# ittb-child ต้องใช้ ittb-demo และมีไฟล์ตั้งค่า: ใช้ทดสอบการถอน (ชุดทดสอบเป็นผู้ติดตั้งเอง)
mkdir -p /srv/child; cd /srv/child
if command -v dpkg-deb >/dev/null; then
  d=$(mktemp -d); mkdir -p $d/DEBIAN $d/etc $d/opt/ittb; chmod 755 $d; echo a > $d/etc/ittb-child.conf; echo a > $d/opt/ittb/child; echo /etc/ittb-child.conf > $d/DEBIAN/conffiles
  printf 'Package: ittb-child\nVersion: 1.0\nArchitecture: all\nDepends: ittb-demo\nMaintainer: ITTB <ittb@example.com>\nDescription: Needs ittb-demo\n' > $d/DEBIAN/control; dpkg-deb -b $d child.deb >/dev/null
else
  printf 'Name: ittb-child\nVersion: 1.0\nRelease: 1\nSummary: Needs ittb-demo\nLicense: MIT\nRequires: ittb-demo\nBuildArch: noarch\n%%description\nx\n%%install\nmkdir -p %%{buildroot}/etc %%{buildroot}/opt/ittb; echo a > %%{buildroot}/etc/ittb-child.conf; echo a > %%{buildroot}/opt/ittb/child\n%%files\n%%config(noreplace) /etc/ittb-child.conf\n/opt/ittb\n' > /tmp/d.spec
  rpmbuild -bb --define "_rpmdir /srv/child" /tmp/d.spec >/dev/null 2>&1; mv noarch/*.rpm child.rpm
fi
cd /srv/repo
if command -v dpkg-deb >/dev/null; then
  : > Packages; for f in *.deb; do dpkg-deb -f $f >> Packages; printf 'Filename: ./%s\nSize: %s\nSHA256: %s\n\n' $f $(stat -c %s $f) $(sha256sum $f | cut -d' ' -f1) >> Packages; done
  echo 'deb [trusted=yes] file:/srv/repo ./' > /etc/apt/sources.list.d/ittb.list; dpkg -i ittb-demo_1.0_all.deb >/dev/null
else
  createrepo_c -q .; printf '[ittb]\nname=ittb\nbaseurl=file:///srv/repo\ngpgcheck=0\n' > /etc/yum.repos.d/ittb.repo; rpm -i ittb-demo-1.0-1.noarch.rpm
fi
rm -f /run/nologin /tmp/ca.crt
