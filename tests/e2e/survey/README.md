# E2E hành trình khảo sát

Chạy từ gốc repo với .NET 10, Node 24, Chromium và SQL Server. Trên Windows, mặc định dùng `(localdb)\MSSQLLocalDB`. Có thể truyền chuỗi kết nối SQL Server qua `SURVEY_SQL_SERVER`. Launcher luôn chọn tên cơ sở dữ liệu mới dạng `ClinicManagement_Survey_<guid>` và dọn cơ sở dữ liệu khi Playwright kết thúc. Tài khoản SQL phải có quyền tạo và xóa cơ sở dữ liệu test.

```sh
npm ci --prefix src/frontend
npm exec --prefix src/frontend -- playwright install chromium
dotnet build tests/e2e/survey/host --configuration Release
node tests/e2e/survey/run.mjs
```

Truyền tên spec hoặc `--grep` để chạy riêng.

```sh
node tests/e2e/survey/run.mjs j04
node tests/e2e/survey/run.mjs --grep 'J6'
```

Vite dùng cổng 5175 và API dùng cổng 5260; đổi bằng `SURVEY_WEB_PORT` và `SURVEY_API_PORT`. API thật chạy qua host test .NET, áp dụng migration và tái sử dụng seed danh mục của ứng dụng. Đồng hồ trình duyệt và ngày nghiệp vụ API cùng theo giờ Việt Nam. Kết quả J1, J3, J5, J6 và J7 được các spec sau dùng lại theo mã nghiệp vụ. Khi chạy lẻ, helper thực hiện các bước chuẩn bị còn thiếu qua UI.

J1, J2 và J4 chạy ở kích thước 1440 × 900 và 390 × 844. J9 gửi câu hỏi vào Copilot thật với bộ định tuyến nội bộ của ứng dụng. Host tắt Gemini và RAG trong mọi lần chạy.

Playwright lưu HTML, ảnh lỗi và trace trong thư mục tạm `cliniccare-survey-results`. Đặt `SURVEY_EVIDENCE` riêng cho mỗi lượt chạy để giữ lại từng báo cáo. Có thể dùng trình duyệt cài sẵn bằng cách đặt `SURVEY_CHROMIUM_CHANNEL=chrome` hoặc `msedge`.
