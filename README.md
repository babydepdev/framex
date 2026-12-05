<p align="center"><img src="logo.png" width="520" alt="FrameX — FiveM Optimize"></p>

# FrameX — FiveM Optimize

โปรแกรมปรับแต่ง Windows 10/11 ให้ FiveM ได้ FPS สูงสุดและลดอาการกระตุก ทุกการเปลี่ยนแปลงถูก backup และกู้คืนได้

- ปรับแต่ง Windows / การ์ดจอ / เครือข่าย สำหรับ FiveM — กดสวิตช์แล้วใช้ทันที ย้อนกลับได้ทุกรายการ
- ประวัติ FPS จากการเล่นจริง, หาสาเหตุที่เกมสะดุด, บอกว่าติด CPU หรือการ์ดจอ, FPS เป้าหมายต่อเซิร์ฟเวอร์
- แถบแสดงปุ่มกด (คีย์บอร์ด + เมาส์) สำหรับอัดคลิป และเป้ากลางจอตั้งค่าได้แบบ Valorant
- Auto mode, Game Booster, ล้างขยะ / cache FiveM, Power plan, วิเคราะห์ crash และเซิร์ฟเวอร์

## ดาวน์โหลด / ติดตั้ง

**[⬇ ดาวน์โหลด FrameX-Setup.exe (เวอร์ชันล่าสุด)](https://github.com/babydepdev/framex/releases/latest/download/FrameX-Setup.exe)** — เปิดแล้วกด ติดตั้ง (ต้องกด Yes ที่ UAC)

ไฟล์ยังไม่ได้ลงนามดิจิทัล Windows จึงเตือนก่อนเปิด:

- เบราว์เซอร์บอกว่าไฟล์ "ไม่ค่อยมีคนดาวน์โหลด" → ในรายการดาวน์โหลดกด **…** → **เก็บไว้ (Keep)**
- หน้าจอสีน้ำเงิน **"Windows protected your PC" / "Windows ปกป้องพีซีของคุณ"** (มีแค่ปุ่ม ไม่ต้องเรียกใช้) → กดตัวหนังสือ **More info / ข้อมูลเพิ่มเติม** ใต้ข้อความ → จะมีปุ่ม **Run anyway / เรียกใช้ต่อไป** โผล่ขึ้นมา → กดปุ่มนั้น
- **"Smart App Control blocked…"** (Windows 11) → Windows Security → App & browser control → Smart App Control → ปิด (ปิดแล้วเปิดคืนไม่ได้ถ้าไม่ลง Windows ใหม่)
- ไฟล์หายเอง / แจ้งว่าเจอไวรัส → Windows Security → Virus & threat protection → Protection history → เลือกรายการ FrameX → **Allow / Restore**
- ติดตั้งลง Program Files ต้องใช้บัญชี admin (เครื่องร้านอินเทอร์เน็ตมักติดตั้งไม่ได้)

ในหน้า Release โหลดแค่ `FrameX-Setup.exe` — `FRAME-X-Setup.exe` คือไฟล์เดียวกัน (ไว้ให้ตัวอัปเดตของ 2.0.0), `.sha256` = ค่าตรวจไฟล์


## License

ใช้งานต้องมีโค้ด License: เปิด FrameX แล้วจะเห็น **Machine ID** ของเครื่อง — ส่งให้ผู้ขายเพื่อรับโค้ด (โค้ดหนึ่งใช้ได้กับเครื่องเดียว)
ไม่มี License ก็ยังกดปุ่ม "กู้คืนค่า Windows ทั้งหมด" ในหน้าใส่ License ได้เสมอ

## ซอร์สโค้ด

ตั้งแต่เวอร์ชันถัดจาก 2.2.0 FrameX เป็นโปรแกรมปิด (closed source) สงวนลิขสิทธิ์ — repo นี้มีไว้สำหรับดาวน์โหลดเท่านั้น
เวอร์ชันถึง 2.2.0 เคยเผยแพร่แบบ MIT License (ดูได้ในประวัติของ repo นี้) และสำเนาของเวอร์ชันเหล่านั้นยังเป็น MIT
