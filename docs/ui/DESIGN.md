# Quy tắc thiết kế giao diện

Bàn làm việc theo phong cách dashboard của Stripe, Linear, GitHub: chữ và số là chính, ít trang trí, viền mảnh thay bóng, một màu nhấn. Quy tắc kỹ thuật chung (antd, token `--cc-*`, trạng thái tải/lỗi/rỗng) xem [AGENTS.md](../../AGENTS.md) và [UI_GUIDELINES.md](../UI_GUIDELINES.md).

## Ngôn ngữ và số liệu

- Số thập phân dùng dấu phẩy, ví dụ 37,2 và 22,5.
- Dùng “Sinh hiệu” và “trợ lý”; không dùng “Copilot” ở chữ hiển thị mới.
- Không chèn từ tiếng Anh trong ngoặc sau nhãn tiếng Việt.
- Không dùng tagline hoặc câu quảng cáo trong giao diện nội bộ và bản in.

## Chữ

- Viết hoa chữ đầu câu cho mọi tiêu đề, nhãn, nút. Danh từ chung (bác sĩ, dược sĩ, khung giờ) viết thường.
- Không in hoa toàn bộ, kể cả bằng CSS `text-transform: uppercase`.
- Không emoji, không icon trang trí cạnh tiêu đề.
- Không lẫn tiếng Anh khi đã có từ tiếng Việt thông dụng.

| Đúng | Sai |
| --- | --- |
| `Đơn chờ cấp` | `ĐƠN THUỐC CHỜ CẤP` |
| `Bàn làm việc bác sĩ` | `Bàn Làm Việc Bác Sĩ`, `🩺 Bàn làm việc` |
| `Lịch trực & khung giờ` | `Lịch trực & Slots` |

## Câu mô tả

Không đặt câu mô tả dưới tiêu đề, trừ khi nó mang thông tin không có ở chỗ khác.

- Đúng: `Ca sáng 07:00–11:30 · Phòng 204` dưới tiêu đề bàn làm việc bác sĩ.
- Sai: `Trung tâm kiểm soát toàn bộ phòng khám` dưới `Tổng quan`.

## Card

- Viền 1px `--cc-color-border`, bo góc 8px, không `box-shadow`, không hiệu ứng nhấc khi hover.
- Không gradient, không viền màu một cạnh (`border-left: 4px solid ...`), không nền màu cho cả khối.

```css
/* Đúng */
.panel { border: 1px solid var(--cc-color-border); border-radius: var(--cc-radius-md); }

/* Sai */
.panel { box-shadow: var(--cc-shadow-md); border-left: 4px solid var(--cc-color-info); }
.panel:hover { transform: translateY(-2px); }
```

## Màu

- Một màu nhấn (`--cc-color-primary`) cho nút chính và đường dẫn chính.
- Màu cảnh báo/nguy hiểm chỉ dùng khi dữ liệu thật sự cần xử lý (ví dụ số đơn chờ cấp > 0).
- Không nền pastel cho icon.

## Số liệu

- Hiển thị số liệu tổng hợp bằng `MetricStrip` (`components/common/MetricStrip.tsx`); số dùng `font-variant-numeric: tabular-nums`.
- Ô cần xử lý dùng `tone="attention"`: chữ giá trị chuyển màu cảnh báo chỉ khi giá trị > 0.
- Ô dẫn tới trang chi tiết dùng `to`, không bọc thêm thẻ.

```tsx
// Đúng
<MetricStrip items={[
    { label: 'Đơn chờ cấp', value: 3, tone: 'attention', to: '/pharmacy/prescriptions' },
    { label: 'Đã cấp hôm nay', value: 12 },
]} />

// Sai: icon nền pastel, nhãn in hoa, màu theo từng ô
<StatCard title="ĐƠN THUỐC CHỜ CẤP" value={3} icon={<Clock />} color="warning" />
```

## Icon

Icon chỉ dùng trong nút, menu và trạng thái. Không dùng icon để trang trí ô số liệu hay tiêu đề khối.

## Điều hướng

Không lặp lại menu sidebar dưới dạng lưới thẻ trên trang. Hành động chính của trang đặt ở `actions` của `PageHeader`.

- Đúng: nút `Tiếp nhận người bệnh`, `Thu ngân` trong phần actions.
- Sai: 8 thẻ "Quản lý dữ liệu & Danh mục" trỏ tới đúng 8 mục đã có ở sidebar.

## Danh sách

Ưu tiên bảng dày thông tin (`DataTable`, hàng 44px) thay cho lưới thẻ. Khối xem nhanh trên bàn làm việc giới hạn 5–8 dòng và có đường dẫn tới trang đầy đủ.

## Trang công khai và trang bệnh nhân

Quy tắc ở mục này chỉ áp dụng cho trang khách và bệnh nhân. Màn hình nhân viên theo các mục phía trên.

- Nền `--cc-paper`, khối nội dung nền trắng, một màu nhấn `--cc-color-public-accent`. Đỏ chỉ dùng cho cấp cứu và lỗi. Mỗi vùng nhìn chỉ có một nút chính.
- Chữ nội dung 16px (`--cc-text-body`), chữ phụ 13–14px (`--cc-text-small`), tiêu đề khung 24px (`--cc-text-panel`). Tối đa 4 cỡ chữ mỗi màn. Tiêu đề trang lấy từ `--cc-font-display`, `--cc-font-title`, `--cc-font-heading`; khoảng cách giữa các phần lấy từ `--cc-section-space`.
- Thẻ bo `--cc-card-radius` (14px), viền mảnh hoặc bóng rất nhẹ `--cc-card-shadow`; khung nổi dùng `--cc-panel-shadow`. Khoảng cách theo bội 4px. Thẻ cùng hàng cao bằng nhau, nút thẳng đáy.
- Chuyển động `--cc-motion-fast` (150ms) khi rê hoặc bấm, `--cc-motion-enter` (260ms) khi khung, thẻ, tin xuất hiện (lớp `cc-enter`). Chỉ đổi `transform` và `opacity`, tắt khi `prefers-reduced-motion`. Nội dung luôn đọc được trong lúc chờ hiệu ứng; khung chờ giữ đúng kích thước.
- Nút nổi của trợ lý không che nút hay chữ: `useLauncherPlacement` đẩy nút lên chỗ trống gần nhất. Không thêm phần tử nổi thứ hai ở góc phải.
- Đặt lịch luôn dùng một form (`components/booking`): khung nổi khi mở từ trợ lý, dạng trang ở `/patient/book`. Không thêm luồng đặt lịch riêng.
- Đoạn chat (`components/assistant`): tin người dùng là bong bóng màu nhấn, tin trợ lý là chữ trơn, chỉ thẻ dữ liệu có nền. Mỗi câu trả lời tối đa một thẻ và 3 gợi ý. Không hiện mã lỗi hay trạng thái kỹ thuật.
- Trang danh sách và tìm kiếm dùng chung `components/public`: `PublicPageHeader` (đường dẫn trang và tiêu đề), `PublicToolbar` (ô tìm, bộ lọc, số kết quả), `PublicCards`, `PublicEmpty`. Trang bệnh nhân bọc trong `PatientPageShell`. Đường dẫn trang chỉ dùng `Breadcrumb`, dấu ngăn "/".
- Mỗi thẻ có một nút chính ở đáy; việc phụ là chữ hoặc nút chữ. Mô tả dài cắt 2 dòng bằng CSS, không ẩn theo độ dài.
- Trang chủ ở 390px dưới 6500px và nút "Đặt lịch khám" nằm trong màn đầu tiên. Khối nhiều thẻ trên điện thoại thì cuộn ngang trong khung riêng, trang không cuộn ngang.
- Ảnh nằm ở `src/frontend/public/images`, là ảnh đời thường cùng tông sáng; ảnh lớn dưới 200 KB, ảnh thẻ dưới 60 KB. Mỗi ảnh mới phải có dòng trong [IMAGE_CREDITS.md](IMAGE_CREDITS.md).
- Không gắn ảnh kho cho bác sĩ có tên; dùng chữ cái đầu tên. Màn hình nhân viên không dùng ảnh trang trí.
