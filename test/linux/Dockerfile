# เครื่อง Linux จำลองที่มี systemd + SSH สำหรับทดสอบ; ผู้ใช้ tester ต้องใส่รหัสผ่านเมื่อใช้ sudo
ARG BASE
FROM $BASE
ARG PW
COPY setup.sh /setup.sh
RUN --mount=type=secret,id=ca sh /setup.sh "$PW"
CMD ["/lib/systemd/systemd"]
