#!/bin/sh
# โดเมนจำลอง: ล็อกเมื่อผิด 5 ครั้ง; u1..u8 ใช้คนละอาการ
set -e; ip=$(hostname -I | cut -d' ' -f1); P='Right-1234'
samba-tool domain provision --realm=LAB.TEST --domain=LAB --server-role=dc --dns-backend=SAMBA_INTERNAL --adminpass="$P" --host-ip="$ip" --host-name=dc1 --option="dns forwarder=8.8.8.8" --option="interfaces=eth0" --option="bind interfaces only=yes" >/tmp/p.log 2>&1 || { tail -20 /tmp/p.log; exit 1; }
samba-tool domain passwordsettings set --account-lockout-threshold=5 --account-lockout-duration=30 --reset-account-lockout-after=30 >/dev/null
for u in good wrong upn locked disabled change expired many many2 page; do samba-tool user create $u "$P" >/dev/null; done
samba-tool user disable disabled; samba-tool user setpassword change --newpassword="$P" --must-change-at-next-login >/dev/null; samba-tool user setexpiry expired --days=0 >/dev/null
samba; sleep 8; for i in 1 2 3 4 5 6; do smbclient -L //$ip -U 'LAB\locked%nope' >/dev/null 2>&1 || true; done
samba-tool user show locked --attributes=badPwdCount,lockoutTime; pkill samba; sleep 3; echo ready $ip
