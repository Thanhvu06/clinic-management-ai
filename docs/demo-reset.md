Chỉ dùng môi trường Development và DB có tên bắt đầu bằng `ClinicCareDemo`; lệnh xóa DB hiện tại rồi migrate và seed theo ngày Việt Nam lúc chạy.
Đặt `ConnectionStrings__ClinicManagementDb` trỏ tới DB demo cần reset, rồi chạy: `dotnet run --project src/backend/ClinicManagement.Api -- --reset-demo`.
Lệnh in server, tên DB và số bản ghi chính sau seed, rồi thoát; cấu hình kết nối và thông tin bí mật chỉ đặt trong môi trường local.

## DB QA khảo sát người dùng

Lệnh `--create-survey-db` tạo DB mới `ClinicCare_QA_Survey_<yyyyMMdd>`: áp toàn bộ migration, chạy seed nền hiện có (tài khoản `@cliniccare.local` mật khẩu `Demo@12345`, bác sĩ, chuyên khoa, cơ sở, giá, thuốc theo lô) rồi thêm bộ dữ liệu khảo sát.
Chỉ chạy ở Development khi bật `DemoSeed:SurveyDataset=true`; tên DB phải đúng mẫu trên. DB đã tồn tại thì lệnh báo lỗi và thoát, không seed lại; seed lỗi giữa chừng thì DB vừa tạo bị xóa.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DemoSeed__SurveyDataset = 'true'
$env:ConnectionStrings__ClinicManagementDb = 'Server=(localdb)\mssqllocaldb;Database=ClinicCare_QA_Survey_20261203;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True'
dotnet run --project src/backend/ClinicManagement.Api --no-launch-profile -- --create-survey-db
```

Dữ liệu tính theo ngày chạy (giờ Việt Nam) với random cố định, nên chạy cùng ngày cho cùng kết quả:

- Khoảng 80 bệnh nhân (giữ nguyên tài khoản mẫu; `patient.07` bị khóa đặt online 30 ngày do 3 lần vắng mặt).
- 8 tuần lịch sử trong ca chuẩn (T2–T6 08:00–11:30, 13:30–17:00; T7 sáng; CN nghỉ): khoảng 75% khám xong, 10% vắng mặt (lệch theo khoa), 12,5% hủy; lượt khám xong có sinh hiệu, chẩn đoán, một phần cận lâm sàng và đơn thuốc, hóa đơn đã thanh toán; vài đăng ký gói khám.
- Hôm nay (ngày làm việc, sau 07:30): 4 người chờ khám của doctor@; lịch chờ xác nhận trong ngày ở giờ còn trống.
- 14 ngày tới: lịch đã xác nhận phủ khoảng 50% slot, 5 lịch chờ xác nhận, 3 yêu cầu đổi/hủy; 2 đơn nghỉ phép chờ duyệt; 3 thuốc dưới mức đặt hàng lại.

Chạy QA trên DB khảo sát như DB QA thường: `DemoSeed__Enabled=false`, `DemoSeed__SlotCoverageOnly=true` để worker chỉ bổ sung ca, slot cho các ngày mới.
