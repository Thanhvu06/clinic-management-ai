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

Chạy DB khảo sát đã có dữ liệu bằng `scripts/qa/start-env.ps1`. Script bật chế độ khảo sát cho DB có tên `ClinicCare_QA_Survey_yyyyMMdd`. Khi khởi động thủ công, đặt `DemoSeed__Enabled=false`, `DemoSeed__SlotCoverageOnly=true` và `DemoSeed__SurveyDataset=true`.

Worker chạy khi API khởi động và lúc 00:05 giờ Việt Nam mỗi ngày. Worker bổ sung ca và slot theo lịch khảo sát đến ít nhất tám tuần tính từ ngày chạy. Khi ngày cuối rơi vào Chủ Nhật, worker phủ đến ngày mở cửa tiếp theo. Bác sĩ Tai Mũi Họng Nguyễn Thị Minh Anh (`bacsi.11@cliniccare.local`, mật khẩu mẫu `Demo@12345`) có ca cùng ngày giờ với BS Phạm Văn Hùng để dùng khi chuyển bác sĩ. Chạy lại chỉ thêm dữ liệu còn thiếu và giữ nguyên lịch hẹn, ca đã có và trạng thái đặt slot.

## Khôi phục LocalDB `MSSQLLocalDB`

Triệu chứng: `sqllocaldb info MSSQLLocalDB` báo `Stopped` trong khi `sqlservr.exe` của instance vẫn chạy, `sqllocaldb start` hoặc chuỗi `(localdb)\mssqllocaldb` báo lỗi, chỉ nối được qua named pipe `np:\\.\pipe\LOCALDB#<id>\tsql\query`.
Không dùng pipe trong cấu hình lâu dài: `<id>` đổi sau mỗi lần instance khởi động lại.

Nguyên nhân đã gặp (12/2026): tiến trình gọi LocalDB API từ môi trường bị hạn chế (shell sandbox của agent) hoặc lúc máy quá tải tiến trình (nhiều agent chạy test song song) không đọc được cấu hình instance trong registry và không khởi tạo được tiến trình.
Application event log có `SQLLocalDB 17.0` mã 262 ("Unexpected error occurred while trying to access the LocalDB instance registry configuration") và mã 528 với lỗi Windows 575.
Lúc đó trạng thái instance (`HKCU\Software\Microsoft\Microsoft SQL Server\UserInstances\{GUID}`, giá trị `InstanceProcessId`) lệch với `sqlservr.exe` thật nên LocalDB API coi instance đã dừng.

Chạy các bước dưới trong PowerShell thường (không sandbox), dừng trước mọi backend, test đang nối LocalDB:

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'SQLLocalDB 17.0' } -MaxEvents 20
(Get-ItemProperty 'HKCU:\Software\Microsoft\Microsoft SQL Server\UserInstances\*').InstanceProcessId
Get-CimInstance Win32_Process -Filter "Name='sqlservr.exe'" | Select-Object ProcessId, CommandLine
sqllocaldb stop MSSQLLocalDB -k
sqllocaldb start MSSQLLocalDB
sqlcmd -S "(localdb)\mssqllocaldb" -E -Q "select name, state_desc from sys.databases"
```

Nếu `stop -k` không dừng được, dừng đúng tiến trình `sqlservr.exe` có `-sLOCALDB#` và thư mục `Instances\mssqllocaldb` trong dòng lệnh, rồi `start` lại.
Sau khi chạy lại, `InstanceProcessId` phải trùng PID `sqlservr.exe` và `sqllocaldb info MSSQLLocalDB` báo `Running`.

Nếu vẫn lỗi thì tạo lại instance; file `.mdf`/`.ldf` của DB người dùng (gồm `ClinicCare_QA_Manual_20261125`, `ClinicCare_QA_Survey_*`) giữ nguyên, chỉ detach rồi attach lại:

1. Khi còn nối được (kể cả qua pipe), ghi lại đường dẫn file: `select db_name(database_id), physical_name from sys.master_files where database_id > 4`.
2. Detach từng DB người dùng: `exec sp_detach_db N'<tên DB>'`.
3. `sqllocaldb stop MSSQLLocalDB -k`, `sqllocaldb delete MSSQLLocalDB`, `sqllocaldb create MSSQLLocalDB -s`.
4. Attach lại từng DB: `create database [<tên DB>] on (filename = N'<file .mdf>'), (filename = N'<file .ldf>') for attach`.
5. Kiểm tra lại bằng `sqlcmd` ở trên, rồi đổi mọi chuỗi kết nối về `Server=(localdb)\mssqllocaldb`.

## Khởi động lại môi trường QA một lệnh

`scripts/qa/start-env.ps1` kiểm/bật LocalDB (tự chuyển sang named pipe nếu alias `(localdb)\mssqllocaldb` hỏng), kiểm/bật Ollama và model `bge-m3`, `qwen2.5:7b`, build backend Release khi commit của worktree đổi, `npm ci` khi thiếu `node_modules`, rồi chạy nền backend + frontend.
Backend chạy Development, `DemoSeed__Enabled=false`, `DemoSeed__SlotCoverageOnly=true`, `Rag__IsEnabled=true`; worker hết hạn chạy mặc định; frontend nhận `VITE_API_BASE_URL` trỏ tới backend. Script không tạo hay xóa DB: DB phải có sẵn.
PID, log và `env.json` ghi vào `E:\test-thu\<yyyyMMdd>-<tên worktree>\`. Cổng đang bận thì script dừng, không tự tắt tiến trình khác.

Worktree lấy từ `origin/main` mới nhất, ví dụ `git worktree add --detach .worktrees/qa-<commit7> origin/main`. Chạy từ gốc repo trong PowerShell:

```powershell
# QA
.\scripts\qa\start-env.ps1 -FrontendPort 5173 -BackendPort 5258 -Database ClinicCare_QA_Survey_20261203 -Worktree .worktrees\qa-<commit7>
# Web test
.\scripts\qa\start-env.ps1 -FrontendPort 5181 -BackendPort 5266 -Database ClinicCare_QA_Survey_20261206 -Worktree .worktrees\webtest-<commit7>
```

Gemini mặc định tắt. Giữ QA 5173/5258 ở chế độ nội bộ. Để bật cho web test 5181/5266, thiết lập biến môi trường `GEMINI_API_KEY` trong phiên PowerShell dùng để chạy script hoặc ở cấp người dùng Windows, rồi thêm `-EnableGemini` vào lệnh web test trên. Script chỉ truyền key cho backend và tự dùng chế độ nội bộ nếu key trống. `env.json` ghi trạng thái bật/tắt qua `geminiEnabled` và model qua `geminiModel`.

Khi bật Gemini, `-GeminiModel` (mặc định `gemini-3.5-flash-lite`) được truyền thành biến môi trường `AiProvider__ModelName`; khi tắt Gemini script không đặt biến này. Lưu ý: backend chạy Development nên nạp user secrets của máy, và `AiProvider:ModelName` trong user secrets ghi đè `appsettings*.json` một cách im lặng; chỉ biến môi trường mới thắng được user secrets. Kiểm tra model thực tế ở dòng log khởi động `Patient AI provider ... enabled with model ... (source: ...)` trong `backend.log`, hoặc dòng "Model chat bệnh nhân" ở thẻ sức khỏe AI của admin.

Lý do mặc định của script là `gemini-3.5-flash-lite` (đo ngày 10/12/2026 trên 20 câu triệu chứng thường, 2 lượt; số liệu ở `E:\test-thu\20261210-gemini-model-compare\`): `gemini-4-hydrogen` 0/8 lần gọi thành công, cả 8 lần đều 503 "high demand"; `gemini-3.5-flash-lite` 15/18; `gemini-3.6-flash` 11/14, có lần backend hết giờ chờ dù Gemini trả 200 muộn. Mặc định trong code (`PatientModelName`) không đổi; script chỉ ghi đè qua `AiProvider__ModelName` khi bật Gemini.

Backend khởi động thủ công cho chatbot bệnh nhân dùng `AiProvider__IsEnabled=true`, `AiProvider__PatientChatOnly=true` và `GEMINI_API_KEY`. Chatbot mặc định dùng `gemini-4-hydrogen` qua Interactions API với mức thinking `low`. Có thể đổi model bằng `AiProvider__ModelName`. Thời gian chờ tối đa 10 giây.

Dừng theo PID đã ghi (`-Name` lấy thư mục chạy mới nhất của worktree đó, hoặc truyền `-RunFolder`):

```powershell
.\scripts\qa\stop-env.ps1 -Name qa-<commit7>
.\scripts\qa\stop-env.ps1 -Name webtest-<commit7>
```

Tham số thêm của `start-env.ps1`: `-Rebuild` build lại backend dù commit không đổi, `-Name` đặt tên thư mục chạy, `-RunRoot` đổi thư mục gốc log, `-UploadsRoot` đổi thư mục tệp tải lên, `-GeminiModel` đổi model Gemini của chat bệnh nhân (chỉ có tác dụng kèm `-EnableGemini`).

Ảnh thuốc và tệp đính kèm cận lâm sàng nằm ngoài worktree, mặc định `<RunRoot>\uploads\<tên DB>\medicines` và `...\diagnostics`, nên đổi worktree không mất ảnh. Mỗi lần chạy, script chép tệp còn trong `uploads` của worktree sang đó (nếu có) và khôi phục ảnh thuốc MED01–MED30 mà DB đang trỏ tới nhưng thiếu file, lấy từ `SeedData/medicine-images` và đặt đúng tên file DB lưu; không sửa DB.
