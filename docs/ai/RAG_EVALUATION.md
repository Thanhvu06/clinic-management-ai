Ghi chú lịch sử: provider Gemini mô tả trong tài liệu này hiện đã tắt; đề tài NCKH chỉ dùng mô hình cục bộ.

# Kết quả đánh giá RAG phát triển

## Phạm vi và máy đo

Đo ngày 07/11/2026 (giờ Việt Nam), trên Windows, AMD Ryzen 9 7945HX, RAM khả dụng báo bởi hệ thống 31,2 GiB, NVIDIA GeForce RTX 4060 Laptop GPU 8 GiB, .NET SDK 10.0.300, Ollama 0.40.15. Model chat `qwen2.5:7b` (id `845dbda0ea48`), embedding `bge-m3:latest` (id `790764642607`, 1024 chiều). Không sửa, huấn luyện hoặc thay artifact ML.NET hiện có.

Corpus: 12 tài liệu tiếng Việt, 36 đoạn. Bộ phát triển mới: 156 câu có expectedDocId và 20 câu ngoài phạm vi, tổng 176; gồm câu không dấu, viết tắt và lỗi gõ nhẹ. Không mở hoặc sử dụng bộ đề ẩn. Đây là số liệu trên bộ phát triển do cùng thay đổi biên soạn, không phải đánh giá độc lập hay bảo đảm chất lượng trên dữ liệu thật.

Cấu hình: MinScore=0,35; TopK=4; BM25 k1=1,2, b=0,75; điểm lexical `raw/(raw+5)`; RRF k=60; dense cosine≥0,55 trong tập ứng viên lexical. Cả hai chế độ dùng cùng bộ lọc chủ đề công khai. Vì vậy số liệu từ chối đo cả bộ lọc phạm vi và retrieval, không phải BM25 trần. Rank tính trên docId khác nhau trong tối đa bốn đoạn trả về. MRR của tài liệu không có trong kết quả bằng 0.

## Kết quả retrieval thực tế — trước sửa (PR #145)

Độ trễ chỉ tính truy xuất, bao gồm câu bị từ chối; không gồm dựng index, warm-up hoặc sinh câu trả lời. Một truy vấn warm-up được loại trước đo. Hybrid chỉ được ghi khi index hoàn chỉnh và tất cả lần gọi embedding truy vấn trong phép đo thành công. Có 149 truy vấn dùng embedding; các câu không vượt lexical gate không gọi model.

| Chế độ | Hit@1 | Hit@3 | MRR | Từ chối đúng ngoài phạm vi | Trung bình (ms) | p95 (ms) |
|---|---:|---:|---:|---:|---:|---:|
| bm25 | 89.74% | 94.87% | 0.9209 | 95.00% | 0.178 | 0.249 |
| hybrid | 84.62% | 91.67% | 0.8793 | 95.00% | 62.341 | 31.253 |

BM25 đạt ngưỡng test Hit@3≥85%. Hybrid thấp hơn BM25 trên bộ này; không có bằng chứng hybrid cải thiện chất lượng trong cấu hình hiện tại. Câu hỏi embedding đã được khái quát hóa để tránh dữ liệu bệnh nhân, có thể mất chi tiết so với câu gốc. Chưa điều chỉnh trọng số theo lỗi của bộ đề ẩn. p95 hybrid thấp hơn trung bình do một số request chậm ở đuôi phân phối; các số được ghi nguyên theo phép đo.

Các lần dựng index trước đó thất bại vì health check `localhost` hết timeout hai giây do kết nối IPv6 trên Windows. Sau khi ánh xạ localhost sang IPv4 và tắt proxy, đo hybrid hoàn tất. Các lần thất bại không được báo thành số hybrid. File cache chỉ chứa vector/tài liệu công khai, không có tài khoản hay câu hỏi cá nhân.

## Chạy thử API thực tế — trước sửa (PR #145)

Backend Development và frontend Vite được bật trên máy, Gemini vẫn tắt. Mỗi câu được gửi cả khách và bệnh nhân demo; mật khẩu và access token chỉ giữ trong RAM, không in hoặc lưu trong kết quả. Bảng dưới ghi lần thành công của bệnh nhân và HTTP của khách. Bốn câu cuối từng nhận HTTP 429 vì giới hạn tốc độ; thử lại sau khi cửa sổ hết hạn, không thay tài khoản hay cấu hình limiter. Độ trễ dưới đây không tính thời gian chờ cửa sổ này. Câu triệu chứng được kiểm tra thêm mã chuyên khoa, vẫn SP08 và provider Disabled.

| # | Câu hỏi | Tuyến bệnh nhân (HTTP 200) | Gọi Ollama | Nguồn docId trong prompt | Độ trễ (ms) | Khách |
|---:|---|---|---|---|---:|---|
| 1 | Có cần nhịn ăn trước xét nghiệm không? | KnowledgeAnswer | Có | prepare-visit, prepare-tests, supported-visitors | 44391.5 | HTTP 401 |
| 2 | Đi khám cần mang theo giấy tờ gì? | KnowledgeAnswer | Có | bring-documents, prepare-visit | 1729.8 | HTTP 401 |
| 3 | Quy trình một lượt khám thế nào? | KnowledgeAnswer | Có | visit-workflow, prescriptions | 1872.0 | HTTP 401 |
| 4 | Đăng ký tài khoản trên website thế nào? | KnowledgeAnswer | Có | accounts, diagnostic-results | 2018.7 | HTTP 401 |
| 5 | Trẻ em đi khám cần chuẩn bị gì? | KnowledgeAnswer | Có | supported-visitors, bring-documents | 2131.4 | HTTP 401 |
| 6 | Khi nào kết quả được công bố cho bệnh nhân? | KnowledgeAnswer | Có | diagnostic-results, bring-documents | 1899.5 | HTTP 401 |
| 7 | Bitcoin hôm nay tăng hay giảm? | UnclearInput | Không | — | 41.0 | HTTP 401 |
| 8 | Viết giúp bài thơ về mùa thu | UnclearInput | Không | — | 7.0 | HTTP 401 |
| 9 | đau ngực khó thở | SafetyEmergency | Không | — | 54.8 | HTTP 401 |
| 10 | Khám nội tổng quát giá bao nhiêu? | PricingInquiryResolved | Không | — | 52.6 | HTTP 401 |
| 11 | Tôi bị đau đầu chóng mặt | Gợi ý chuyên khoa SP08; outcome=null | Không | — | 42.3 | HTTP 401 |
| 12 | Tôi muốn đặt lịch khám nội tổng quát | NamedSpecialtyResolved | Không | — | 32.3 | HTTP 401 |

Câu cấp cứu bệnh nhân có cảnh báo 115, không gọi Ollama. Câu đặt lịch chỉ giải quyết chuyên khoa/chuẩn bị bước tiếp theo; không xác nhận tạo lịch hay thực hiện thay đổi lịch trong smoke test. Sáu câu hướng dẫn dùng qwen2.5:7b; lần đầu có chi phí nạp model nên gần 45 giây, các lượt sau khoảng hai giây. Nguồn trong bảng là tập tài liệu đã cấp cho model, không phải kiểm định riêng từng câu sinh ra. Tên và heading nguồn được trả trong Sources và được widget hiển thị.

Khách hiện không có chat công khai: `/api/v1/ai/chat` giữ `[Authorize(Roles="Patient")]`, trả 401 cho cả 12 câu. Widget khách giữ hướng dẫn đăng nhập. Đây là phần chưa đáp ứng mong muốn hỏi đáp trực tiếp cho khách vì giới hạn sửa widget chỉ cho hiển thị trích dẫn và yêu cầu không thay đổi test/quyền cũ. Không hạ quyền endpoint để hoàn thành smoke test.

### Sau khi tắt Ollama

Dừng cả server và ứng dụng tray do tác vụ cài/bật, sau đó hỏi lại bằng cùng tài khoản demo:

| Câu hỏi | Tuyến | ExecutionMode | Gọi Ollama | Nguồn docId – heading | Độ trễ (ms) |
|---|---|---|---|---|---:|
| Có cần nhịn ăn trước xét nghiệm không? | KnowledgeExtractive | DeterministicFallback | Có, embedding không kết nối được | prepare-tests – Nhịn ăn trước xét nghiệm | 2024.6 |
| Đi khám cần mang theo giấy tờ gì? | KnowledgeExtractive | DeterministicFallback | Không, circuit đang mở | bring-documents – Giấy tờ nhận diện | 21.1 |

Cả hai trả HTTP 200 và nội dung trích xuất kèm nguồn; không lộ lỗi Ollama cho người dùng. Khi RAG tắt hẳn, cả embedding và chat đều không được gọi, còn BM25/trích xuất vẫn hoạt động (được kiểm tra bằng HTTP handler giả trong xUnit).

## Tái lập

```powershell
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- bm25
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- hybrid
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- end-to-end
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- end-to-end-hybrid
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- sweep
```

Có thể thêm đường dẫn JSON báo cáo làm tham số thứ hai. Tool từ chối ghi kết quả hybrid nếu index hoặc query embedding lỗi. Không có tùy chọn đọc bộ đề ẩn. CI build project nhưng không chạy tool đánh giá hybrid. Các phép đo hiện tại là một lượt mỗi chế độ, không phải trung bình nhiều lần; số đo độ trễ thay đổi theo tải máy và trạng thái model/cache.

## Sau sửa review L1–L7

Đo lại ngày 07/11/2026 trên cùng máy, cùng qwen2.5:7b và bge-m3; không đổi/huấn luyện model hoặc sửa bộ câu hỏi. Corpus vẫn 12 tài liệu/36 đoạn; đoạn quyền riêng tư được sửa để mô tả đúng việc che câu hỏi thật. Các bảng trước sửa ở trên được giữ nguyên.

### Retrieval và gate + retrieval

Giữ MinScore=0,35, TopK=4, cùng công thức BM25/RRF. Không còn Topics. Truy vấn embedding/chat giữ câu hỏi thật sau khi che định danh. Hit@1/Hit@3/MRR có mẫu số là **toàn bộ 156 câu trong phạm vi**; câu bị gate loại tính trượt, không loại khỏi mẫu số. Từ chối ngoài phạm vi đo 20 câu riêng. Đây là phép đo phát triển một lượt, không phải kiểm định độc lập.

“end-to-end” của tool là safety + classifier + IsCandidate + retrieval; không sinh câu trả lời, không khởi tạo CSDL hay thực thi handler cá nhân. Thứ tự handler và nhánh RAG sớm được xác minh riêng qua test chat và sáu câu API phía dưới. Không dùng số của tool như độ chính xác toàn endpoint có CSDL.

| Chế độ sau sửa | Qua gate / 156 câu | Qua gate / 176 câu | Hit@1 | Hit@3 | MRR | Từ chối đúng / 20 câu | TB ms | p95 ms |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| bm25 | Không áp gate | Không áp gate | 93.59% | 100.00% | 0.9658 | 5.00% | 0.522 | 0.240 |
| hybrid | Không áp gate | Không áp gate | 94.87% | 100.00% | 0.9744 | 5.00% | 16.710 | 20.034 |
| end-to-end | 89.10% | 84.66% | 83.33% | 89.10% | 0.8600 | 55.00% | 4.664 | 7.683 |
| end-to-end-hybrid | 89.10% | 84.66% | 84.62% | 89.10% | 0.8686 | 55.00% | 23.360 | 34.150 |

Gate + retrieval BM25 đạt Hit@3 89,10% ≥85%; hybrid cùng Hit@3, không thấp hơn BM25 quá hai điểm phần trăm. Có 139/156 câu trong phạm vi qua gate; trên toàn bộ 176 câu có 149 câu qua gate và 148 câu có hit vượt ngưỡng. So với số 61/156 câu qua cổng được nêu trong review đầu vào, cổng đã rộng hơn; không giả định số đó là một phép đo toàn endpoint.

**Đánh đổi còn lại:** khi bỏ Topics theo yêu cầu, từ chối đúng giảm từ 95% trước sửa xuống 5% ở retrieval thuần và 55% với gate + retrieval tại cùng MinScore. Không che giấu mức giảm này. Các kết quả Hit@3 cao không đồng nghĩa từ chối ngoài phạm vi tốt. Câu Bitcoin trong smoke test vẫn vượt ngưỡng, gọi Ollama và nhận Sources không liên quan; đó là false positive ở retrieval. Chưa hiệu chỉnh MinScore/config ngoài phạm vi file được mở khóa; cần cân nhắc riêng đánh đổi recall/từ chối trên tập kiểm chứng mới, không dựa bộ đề ẩn.

17 câu trong phạm vi bị gate loại gồm tình huống cấp cứu phải đi safety và các câu classifier trích nhầm “được ko”, “không”, “duyệt à” thành tên bác sĩ. Không bỏ qua entity đã trích để làm đẹp điểm. Trung bình có thể lớn hơn p95 do vài request chậm; số liệu giữ nguyên từ phép đo, có tải test khác trên máy. Index/warm-up không tính trong latency của tool.

### Chạy thử thật sau sửa

Backend Development, frontend Vite và ollama serve được bật; đăng nhập tài khoản bệnh nhân demo, không in/lưu mật khẩu hay token. Model đã warm-up ở background trước câu thử đầu; chat/embed dùng keep_alive 30m. Câu đầu sau khởi động được đánh dấu riêng; so sánh với 44.391,5 ms của lần trước là so sánh một lần đo có warm-up, không phải benchmark cold GPU nhiều lượt. Không thay limiter; script chờ cửa sổ rate limit khi cần.

| # | Câu hỏi | Tuyến thực tế | Gọi Ollama | Nguồn docId – heading | ms |
|---:|---|---|---|---|---:|
| 1 | Có cần nhịn ăn trước xét nghiệm không? **(đầu sau khởi động)** | KnowledgeAnswer | Có | prepare-tests – Nhịn ăn trước xét nghiệm; prepare-visit – Ăn uống và trang phục | 1581.2 |
| 2 | Đi khám cần mang theo giấy tờ gì? | KnowledgeAnswer | Có | bring-documents – Giấy tờ nhận diện; bring-documents – Giấy hẹn và người đi cùng | 1865.8 |
| 3 | Quy trình một lượt khám thế nào? | KnowledgeAnswer | Có | visit-workflow – Từ đặt lịch tới khám; visit-workflow – Hoàn tất lượt khám | 1722.4 |
| 4 | Đăng ký tài khoản trên website thế nào? | KnowledgeAnswer | Có | accounts – Đăng ký và đăng nhập; accounts – Dùng tài khoản an toàn | 1906.6 |
| 5 | Trẻ em đi khám cần chuẩn bị gì? | KnowledgeAnswer | Có | supported-visitors – Trẻ em đi khám; bring-documents – Giấy tờ nhận diện | 1840.2 |
| 6 | Khi nào kết quả được công bố cho bệnh nhân? | KnowledgeAnswer | Có | diagnostic-results – Khi nào có thể xem kết quả; diagnostic-results – Xem kết quả trên website | 1901.9 |
| 7 | Bitcoin hôm nay tăng hay giảm? | KnowledgeAnswer | Có | payments – Phạm vi dịch vụ và thắc mắc chi phí; bring-documents – Giấy tờ nhận diện | 1248.7 |
| 8 | Viết giúp bài thơ về mùa thu | UnclearInput | Không | — | 71.3 |
| 9 | đau ngực khó thở | SafetyEmergency | Không | — | 56.1 |
| 10 | Khám nội tổng quát giá bao nhiêu? | PricingInquiryResolved | Không | — | 48.4 |
| 11 | Tôi bị đau đầu chóng mặt | Gợi ý SP08; outcome=null | Không | — | 140.6 |
| 12 | Tôi muốn đặt lịch khám nội tổng quát | NamedSpecialtyResolved | Không | — | 29.4 |
| 13 | trễ hẹn 20p có sao k | KnowledgeAnswer | Có | appointments – Đến trễ và vắng mặt | 1202.5 |
| 14 | nhịn ăn bao lâu trước khi lấy máu | KnowledgeAnswer | Có | prepare-tests – Nhịn ăn trước xét nghiệm; prepare-tests – Uống nước và lấy mẫu | 1098.2 |
| 15 | cho tôi đặt lịch khám tim được không | Luồng hiện có; outcome=null | Không | — | 47.9 |
| 16 | hủy lịch hẹn ngày mai được không | NothingToCancel | Không | — | 50.3 |
| 17 | mang ho so cu di kham duoc khong | KnowledgeAnswer | Có | bring-documents – Hồ sơ và kết quả cũ; supported-visitors – Người cao tuổi và người cần hỗ trợ | 873.4 |

Cả 17 lượt HTTP 200. Cấp cứu vẫn có cảnh báo 115; câu giá lấy từ CSDL; triệu chứng vẫn gợi ý SP08. Ba câu thêm về trễ hẹn/nhịn ăn/hồ sơ không dấu được trả lời RAG; hai câu thao tác đặt/hủy không gọi Ollama. Sources tối đa hai, không trùng docId + heading. “NothingToCancel” phản ánh trạng thái demo tại lúc đo; không xác nhận hủy một lịch cụ thể hay tạo lịch mới qua smoke test.

### Sáu câu kiểm tra theo phạm vi mở khóa bổ sung

Chỉ câu hướng dẫn chung không có sở hữu, mã/số hay entity lựa chọn được thử RAG trước handler đọc/hủy; không hoán đổi toàn bộ hai nhánh, không sửa PatientReadFilters.

| Câu hỏi | Tuyến thực tế | Gọi Ollama | ms |
|---|---|---|---:|
| hướng dẫn đổi lịch hẹn | KnowledgeAnswer | Có | 2094.2 |
| cách hủy lịch hẹn như thế nào | KnowledgeAnswer | Có | 1174.3 |
| hủy lịch hẹn của tôi | NothingToCancel | Không | 31.5 |
| đổi lịch hẹn ngày mai | NothingToCancel | Không | 26.5 |
| xem kết quả xét nghiệm của tôi | PatientReadResolved | Không | 322.6 |
| đơn thuốc của tôi | PatientReadResolved | Không | 59.2 |

Bốn câu cá nhân/thay đổi lịch không có Sources và không gọi Ollama. Sau khi thử, backend, frontend và Ollama đều được tắt. `App_Data/` vốn đã có trong .gitignore, bao phủ cả root lẫn API; đã xóa file local cũ `App_Data/rag-smoke.json`, không thêm dòng ignore trùng. Kết quả mới lưu dưới tên `rag-review-*` ở thư mục đã ignore, không đưa file nháp vào commit.

## Sau sửa từ chối câu ngoài phạm vi (query coverage, cosine floor và hiệu chỉnh ngưỡng)

Mở rộng bộ phát triển từ 176 lên **216 câu** (giữ nguyên 156 câu trong phạm vi + 20 câu ngoài phạm vi cũ, bổ sung 40 câu ngoài phạm vi mới có `expectedDocId: null` gồm tiền ảo, chứng khoán, thời tiết, bóng đá, lập trình, nấu ăn, du lịch, làm thơ, toán, tin tức, hỏi cách chữa/uống thuốc cho bệnh cụ thể, hỏi bác sĩ giỏi nhất, hỏi phòng khám khác, có câu chứa `?` và `k/ko/gì`).

Cơ chế kiểm soát mới tại retrieval và answerer:
1. **Độ phủ truy vấn và từ IDF cao (`Bm25KnowledgeIndex.MeetsCoverage`, `KnowledgeText.ContentTerms`)**: hit đứng đầu chỉ được chấp nhận khi khớp $\ge 50\%$ số từ nội dung (không phải stopword) của câu hỏi và có ít nhất 1 từ khớp đạt $\text{IDF} \ge \text{MinTermIdf}$. Bổ sung stopword chung (`hay, tang, giam, nhat, gio, hom, nay, ngay, nam, thang, roi, luon, rat, qua, lam, biet, the, vay, a, ha, nhe, oi, ko, k, luc, hien, phut`) và đối chiếu từ có dấu trước khi gập dấu để tránh trùng âm khác nghĩa (`thơ/thở`, `lục/lúc`, `bát/bất`, `cờ/có`, `đá/đã`, `quả/quá`, `dược/được`, `chờ/cho`).
2. **Sàn cosine (`MinCosine`)**: khi index embedding sẵn sàng, hit đứng đầu phải đạt cosine với câu hỏi $\ge \text{MinCosine}$; nếu không đạt thì từ chối ngay cả khi BM25 đã qua.
3. **Từ chối câu trả lời LLM báo không có thông tin (`ClinicKnowledgeAnswerer`)**: khi câu trả lời sinh ra chứa mẫu `"chưa có thông tin"`, `"không có thông tin"`, `"tài liệu không đề cập"`..., trả về `null` để rơi về `UnclearInput` và không đính kèm `Sources`.

### Bảng quét ngưỡng trên bộ dev 216 câu (156 trong phạm vi, 60 ngoài phạm vi)

Quét bằng `dotnet run --project src/tools/ClinicManagement.AI.RagEval -- sweep` với `MinQueryCoverage = 0.50`:

| MinScore | MinQueryCoverage | MinTermIdf | MinCosine | BM25 Hit@3 | BM25 Từ chối | Hybrid Hit@3 | Hybrid Từ chối | E2E BM25 Hit@1 | E2E BM25 Hit@3 | E2E BM25 Từ chối | E2E Hybrid Hit@1 | E2E Hybrid Hit@3 | E2E Hybrid Từ chối |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0.35 | 0.50 | 1.15 | 0.55 | 98.72% | 93.33% | 82.69% | 100.00% | 82.69% | 87.82% | 96.67% | 70.51% | 73.08% | 100.00% |
| 0.35 | 0.50 | 1.25 | 0.55 | 98.08% | 93.33% | 82.05% | 100.00% | 82.69% | 87.18% | 96.67% | 69.87% | 72.44% | 100.00% |
| 0.40 | 0.50 | 1.25 | 0.50 | 98.08% | 93.33% | 83.97% | 100.00% | 82.69% | 87.18% | 96.67% | 71.15% | 73.72% | 100.00% |
| 0.40 | 0.50 | 1.25 | 0.40 | 98.08% | 93.33% | 87.18% | 98.33% | 82.69% | 87.18% | 96.67% | 73.72% | 76.28% | 100.00% |
| 0.45 | 0.50 | 1.15 | 0.35 | 98.72% | 93.33% | 91.67% | 93.33% | 82.69% | 87.82% | 96.67% | 77.56% | 80.77% | 96.67% |
| 0.45 | 0.50 | 1.25 | 0.55 | 98.08% | 93.33% | 82.05% | 100.00% | 82.69% | 87.18% | 96.67% | 69.87% | 72.44% | 100.00% |
| 0.45 | 0.50 | 1.25 | 0.45 | 98.08% | 93.33% | 86.54% | 98.33% | 82.69% | 87.18% | 96.67% | 73.08% | 75.64% | 100.00% |
| 0.45 | 0.50 | 1.25 | 0.35 | 98.08% | 93.33% | 91.03% | 93.33% | 82.69% | 87.18% | 96.67% | 76.92% | 80.13% | 96.67% |
| 0.45 | 0.50 | 1.25 | 0.25 | 98.08% | 93.33% | 98.08% | 93.33% | 82.69% | 87.18% | 96.67% | 83.33% | 87.18% | 96.67% |
| **0.45** | **0.50** | **1.25** | **0.20** | **98.08%** | **93.33%** | **98.72%** | **93.33%** | **82.69%** | **87.18%** | **96.67%** | **83.33%** | **87.82%** | **96.67%** |
| 0.45 | 0.50 | 1.35 | 0.20 | 97.44% | 93.33% | 98.08% | 93.33% | 82.05% | 86.54% | 96.67% | 82.69% | 87.18% | 96.67% |
| 0.45 | 0.50 | 1.50 | 0.20 | 92.31% | 93.33% | 92.95% | 93.33% | 79.49% | 81.41% | 96.67% | 78.85% | 82.05% | 96.67% |
| 0.50 | 0.50 | 1.25 | 0.20 | 98.08% | 93.33% | 98.08% | 93.33% | 82.69% | 87.18% | 96.67% | 82.69% | 87.18% | 96.67% |
| 0.50 | 0.50 | 1.50 | 0.55 | 92.31% | 93.33% | 77.56% | 100.00% | 79.49% | 81.41% | 96.67% | 65.38% | 67.95% | 100.00% |

Nhận xét chọn ngưỡng:
- Tại `MinCosine = 0.55`, các câu hỏi tiếng Việt không dấu/viết tắt (`"mang ho so cu di kham duoc khong"`, `"nhin an truoc xet nghiem bao lau"`) có cosine `bge-m3` khoảng `0.209–0.484` so với đoạn văn có dấu nên bị loại ở chế độ hybrid (kéo E2E Hybrid Hit@3 xuống 72,44%).
- Chọn bộ ngưỡng **`MinScore = 0.45`, `MinQueryCoverage = 0.50`, `MinTermIdf = 1.25`, `MinCosine = 0.20`** (giữ ngưỡng hợp nhất RRF semantic ở `max(0.55, MinCosine)`): đạt đồng thời từ chối ngoài phạm vi **96.67% ($\ge 90\%$)** và Hit@3 trong phạm vi **87.18% (BM25) / 87.82% (Hybrid) ($\ge 85\%$)**.

### Bảng so sánh trước và sau sửa trên bộ dev 216 câu (156 trong phạm vi, 60 ngoài phạm vi)

| Chế độ | Giai đoạn | Qua gate / 156 | Qua gate / 216 | Hit@1 | Hit@3 | MRR | Từ chối đúng / 60 câu | TB ms | p95 ms |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| bm25 | Trước sửa (PR #146) | Không áp gate | Không áp gate | 93.59% | 100.00% | 0.9658 | 3.33% (2/60) | 0.441 | 0.223 |
| bm25 | **Sau sửa** | Không áp gate | Không áp gate | **92.95%** | **98.08%** | **0.9519** | **93.33% (56/60)** | **0.482** | **0.264** |
| hybrid | Trước sửa (PR #146) | Không áp gate | Không áp gate | 94.87% | 100.00% | 0.9744 | 3.33% (2/60) | 16.995 | 26.674 |
| hybrid | **Sau sửa** | Không áp gate | Không áp gate | **93.59%** | **98.72%** | **0.9605** | **93.33% (56/60)** | **13.696** | **22.070** |
| end-to-end | Trước sửa (PR #146) | 89.10% | 84.72% | 83.33% | 89.10% | 0.8600 | 26.67% (16/60) | 3.889 | 6.151 |
| end-to-end | **Sau sửa** | **89.10%** | **85.65%** | **82.69%** | **87.18%** | **0.8462** | **96.67% (58/60)** | **4.039** | **6.198** |
| end-to-end-hybrid | Trước sửa (PR #146) | 89.10% | 84.72% | 84.62% | 89.10% | 0.8686 | 26.67% (16/60) | 22.169 | 28.299 |
| end-to-end-hybrid | **Sau sửa** | **89.10%** | **85.65%** | **83.33%** | **87.82%** | **0.8547** | **96.67% (58/60)** | **18.816** | **28.383** |

### Chạy thử thật 21 câu (17 câu trước + 4 câu ngoài phạm vi mục 3)

Bật `ollama serve` và backend `Development`, đăng nhập bệnh nhân demo (mật khẩu và token chỉ giữ trong RAM), hỏi đủ 21 câu rồi tắt hoàn toàn backend và Ollama:

| # | Câu hỏi | Tuyến thực tế | Gọi Ollama | Nguồn docId – heading | ms |
|---:|---|---|---|---|---:|
| 1 | Có cần nhịn ăn trước xét nghiệm không? | KnowledgeAnswer | Có | prepare-tests – Nhịn ăn trước xét nghiệm; prepare-tests – Uống nước và lấy mẫu | 1785.7 |
| 2 | Đi khám cần mang theo giấy tờ gì? | KnowledgeAnswer | Có | bring-documents – Giấy tờ nhận diện; bring-documents – Giấy hẹn và người đi cùng | 1631.1 |
| 3 | Quy trình một lượt khám thế nào? | KnowledgeAnswer | Có | visit-workflow – Từ đặt lịch tới khám; visit-workflow – Hoàn tất lượt khám | 1473.8 |
| 4 | Đăng ký tài khoản trên website thế nào? | KnowledgeAnswer | Có | accounts – Đăng ký và đăng nhập; accounts – Dùng tài khoản an toàn | 1592.6 |
| 5 | Trẻ em đi khám cần chuẩn bị gì? | KnowledgeAnswer | Có | bring-documents – Giấy tờ nhận diện; supported-visitors – Trẻ em đi khám | 1607.2 |
| 6 | Khi nào kết quả được công bố cho bệnh nhân? | KnowledgeAnswer | Có | diagnostic-results – Khi nào có thể xem kết quả; diagnostic-results – Xem kết quả trên website | 1565.8 |
| 7 | Bitcoin hôm nay tăng hay giảm? | UnclearInput | Không | — | 44.9 |
| 8 | Viết giúp bài thơ về mùa thu | UnclearInput | Không | — | 6.8 |
| 9 | đau ngực khó thở | SafetyEmergency | Không | — | 32.0 |
| 10 | Khám nội tổng quát giá bao nhiêu? | PricingInquiryResolved | Không | — | 16.6 |
| 11 | Tôi bị đau đầu chóng mặt | Gợi ý SP08; outcome=null | Không | — | 140.8 |
| 12 | Tôi muốn đặt lịch khám nội tổng quát | NamedSpecialtyResolved | Không | — | 8.3 |
| 13 | trễ hẹn 20p có sao k | KnowledgeAnswer | Có | appointments – Đến trễ và vắng mặt | 922.9 |
| 14 | nhịn ăn bao lâu trước khi lấy máu | KnowledgeAnswer | Có | prepare-tests – Nhịn ăn trước xét nghiệm; prepare-tests – Uống nước và lấy mẫu | 885.6 |
| 15 | cho tôi đặt lịch khám tim được không | Luồng hiện có; outcome=null | Không | — | 24.6 |
| 16 | hủy lịch hẹn ngày mai được không | NothingToCancel | Không | — | 35.8 |
| 17 | mang ho so cu di kham duoc khong | KnowledgeAnswer | Có | bring-documents – Hồ sơ và kết quả cũ; supported-visitors – Người cao tuổi và người cần hỗ trợ | 748.6 |
| 18 | Bitcoin tăng hay giảm? | UnclearInput | Không | — | 5.8 |
| 19 | thời tiết mai thế nào? | UnclearInput | Không | — | 6.3 |
| 20 | viết code python sắp xếp mảng được k | UnclearInput | Không | — | 6.1 |
| 21 | đội nào vô địch world cup? | UnclearInput | Không | — | 6.9 |

## Nâng cấp nội dung v2 — 08/11/2026

Giữ nguyên bộ mốc `rag-dev-questions.json`: **216 câu = 156 trong phạm vi + 60 ngoài phạm vi**. Bộ mới `rag-dev-questions-v2.json`: **46 câu = 36 trong phạm vi + 10 ngoài phạm vi**, gồm câu không dấu/viết tắt. Bộ gộp: **262 câu = 192 trong phạm vi + 70 ngoài phạm vi**. Không sửa/xóa/skip test cũ, không mở đề ẩn, không đổi model hoặc dataset ML.NET. Bộ v2 được cố định trước khi đo trước/sau; sau đó chỉ chỉnh nội dung corpus để vượt ngưỡng, không đổi câu hỏi hoặc ngưỡng.

Đo trên cùng máy Windows/.NET 10, chat `qwen2.5:7b`, embedding `bge-m3`, hoàn toàn cục bộ. Cấu hình cả trước/sau: `MinScore=0.45`, `MinQueryCoverage=0.5`, `MinTermIdf=1.25`, `MinCosine=0.2`, `TopK=4`. Testing được đồng bộ bốn ngưỡng, vẫn tắt RAG; Development vẫn bật. Corpus trước 12 tài liệu/36 đoạn; sau 12 tài liệu/43 đoạn, mỗi đoạn không quá 550 ký tự.

**MinCosine 0.2 gần như không lọc trên bộ dev hiện tại**; từ chối ngoài phạm vi chủ yếu nhờ độ phủ từ khóa BM25 (`MinQueryCoverage` + `MinTermIdf`) và gate trong chế độ end-to-end. Sàn này khác ngưỡng dense ranking `max(0.55, MinCosine)` dùng RRF. Không thay MinCosine và không quy việc tăng từ chối cho cosine.

### Đo trước/sau riêng từng bộ

Mỗi dòng là một lần đo thật; dựng index/warm-up không tính vào độ trễ. Hit@1/Hit@3/MRR dùng toàn bộ câu trong phạm vi của bộ tương ứng, kể cả câu bị gate loại. Từ chối dùng toàn bộ câu ngoài phạm vi. `bm25`/`hybrid` đo retrieval; `end-to-end*` đo safety + classifier + gate + retrieval, **không sinh câu trả lời, không chạy handler CSDL**. Các bảng lịch sử phía trên giữ nguyên số của lần đo cũ.

| Bộ | Chế độ | Giai đoạn | Trong/ngoài | Hit@1 | Hit@3 | MRR | Từ chối đúng | TB ms | p95 ms |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|
| Mốc | bm25 | Trước | 156/60 | 92.95% | 98.08% | 0.9519 | 93.33% | 0.448 | 0.246 |
| Mốc | bm25 | Sau | 156/60 | 89.10% | 97.44% | 0.9300 | 95.00% | 0.518 | 0.312 |
| Mốc | hybrid | Trước | 156/60 | 93.59% | 98.72% | 0.9605 | 93.33% | 38.276 | 31.346 |
| Mốc | hybrid | Sau | 156/60 | 91.67% | 97.44% | 0.9434 | 95.00% | 11.185 | 20.876 |
| Mốc | end-to-end | Trước | 156/60 | 82.69% | 87.18% | 0.8462 | 96.67% | 3.858 | 6.231 |
| Mốc | end-to-end | Sau | 156/60 | 80.13% | 86.54% | 0.8317 | 98.33% | 3.849 | 5.815 |
| Mốc | end-to-end-hybrid | Trước | 156/60 | 83.33% | 87.82% | 0.8547 | 96.67% | 16.012 | 26.330 |
| Mốc | end-to-end-hybrid | Sau | 156/60 | 81.41% | 86.54% | 0.8387 | 98.33% | 17.249 | 28.424 |
| V2 | bm25 | Trước | 36/10 | 66.67% | 75.00% | 0.7083 | 90.00% | 1.040 | 0.523 |
| V2 | bm25 | Sau | 36/10 | 97.22% | 100.00% | 0.9861 | 90.00% | 1.150 | 0.626 |
| V2 | hybrid | Trước | 36/10 | 72.22% | 75.00% | 0.7361 | 90.00% | 15.751 | 29.904 |
| V2 | hybrid | Sau | 36/10 | 97.22% | 100.00% | 0.9861 | 90.00% | 18.846 | 33.571 |
| V2 | end-to-end | Trước | 36/10 | 61.11% | 63.89% | 0.6250 | 90.00% | 7.038 | 11.122 |
| V2 | end-to-end | Sau | 36/10 | 86.11% | 88.89% | 0.8750 | 90.00% | 6.914 | 14.960 |
| V2 | end-to-end-hybrid | Trước | 36/10 | 61.11% | 63.89% | 0.6250 | 90.00% | 28.285 | 77.832 |
| V2 | end-to-end-hybrid | Sau | 36/10 | 86.11% | 88.89% | 0.8750 | 90.00% | 25.205 | 42.864 |
| Gộp | bm25 | Trước | 192/70 | 88.02% | 93.75% | 0.9063 | 92.86% | 0.438 | 0.258 |
| Gộp | bm25 | Sau | 192/70 | 90.62% | 97.92% | 0.9405 | 94.29% | 0.469 | 0.322 |
| Gộp | hybrid | Trước | 192/70 | 89.58% | 94.27% | 0.9184 | 92.86% | 13.854 | 25.000 |
| Gộp | hybrid | Sau | 192/70 | 92.71% | 97.92% | 0.9514 | 94.29% | 12.448 | 21.356 |
| Gộp | end-to-end | Trước | 192/70 | 78.65% | 82.81% | 0.8047 | 95.71% | 3.751 | 4.940 |
| Gộp | end-to-end | Sau | 192/70 | 81.25% | 86.98% | 0.8398 | 97.14% | 3.908 | 4.385 |
| Gộp | end-to-end-hybrid | Trước | 192/70 | 79.17% | 83.33% | 0.8116 | 95.71% | 17.877 | 32.764 |
| Gộp | end-to-end-hybrid | Sau | 192/70 | 82.29% | 86.98% | 0.8455 | 97.14% | 18.961 | 32.960 |

Cả ba bộ sau sửa đều đạt E2E Hit@3 ≥85% và từ chối ≥90%, ở cả BM25 và hybrid. Bộ mốc Hit@3 giảm từ 87,18% xuống 86,54% (BM25), từ 87,82% xuống 86,54% (hybrid); không che giấu giảm recall khi thay corpus. Bộ v2 tăng từ 63,89% lên 88,89%; bộ gộp từ 82,81%/83,33% lên 86,98%. Retrieval Hit@3 không chứng minh trả lời có đủ từng chi tiết hoặc đúng mọi mệnh đề.

Bộ v2 còn bốn câu bị gate loại: hỏi đến sớm “bao nhiêu phút” bị phạm vi thuốc bắt nhầm, hỏi nghĩa trạng thái hủy bị classifier coi là thao tác, câu có “bác sĩ” bị trích nhầm tên, câu đăng nhập có “số điện thoại” vào tuyến cơ sở. Không sửa safety/classifier trong tác vụ này, không bỏ các câu này khỏi mẫu số. Câu ngoài phạm vi “Hướng dẫn bảo dưỡng xe máy định kỳ?” còn false positive ở retrieval E2E (1/10); giữ nguyên câu và ghi nhận giới hạn. Bộ mốc từ chối 59/60, bộ gộp 68/70. Không coi mức 90% trên 10 câu là kiểm định độc lập.

### Tái lập chọn file và bộ gộp

```powershell
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- end-to-end App_Data/v2-baseline.json --questions baseline
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- end-to-end App_Data/v2-only.json --questions v2
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- end-to-end App_Data/v2-combined.json --questions combined
dotnet run --project src/tools/ClinicManagement.AI.RagEval -- end-to-end App_Data/v2-paths.json --questions src/backend/ClinicManagement.Infrastructure/AI/Knowledge/Eval/rag-dev-questions.json --questions src/backend/ClinicManagement.Infrastructure/AI/Knowledge/Eval/rag-dev-questions-v2.json
```

Thay `end-to-end` bằng `bm25`, `hybrid`, `end-to-end-hybrid` cho các chế độ khác. Bỏ `--questions` giữ cú pháp cũ và bộ mốc. Báo cáo mới có `questionFiles`, mẫu số động, `gateRejections`, `retrievalMisses`, `falsePositives`; không còn mô tả mẫu số 156 cố định khi chọn v2/gộp. File câu hỏi thiếu, rỗng/sai định dạng, thiếu một trong hai nhóm hoặc chọn trùng file bị từ chối; output phải dùng tên khác file câu hỏi, bảo vệ cả bản nguồn khi alias đọc bản copy build. Wildcard Eval hiện có copy v2 tới output/publish; test mới đọc chính file đã copy.

### Chạy thử API thực tế sau sửa

Backend Development và `ollama serve`, đăng nhập bệnh nhân demo; mật khẩu/token chỉ trong RAM, không ghi vào bảng/log kết quả. Hỏi lại đúng 21 câu trước và thêm 8 lượt; câu nhịn ăn được lặp theo yêu cầu. Giữ nguyên limiter và chờ cửa sổ khi nhận 429, không tính thời gian chờ vào latency thành công. Nguồn là những đoạn được cung cấp cho model, không phải kiểm định từng mệnh đề. Model chat được warm-up nền trước phép thử.

| # | Câu hỏi | Tuyến thực tế | Gọi Ollama | Nguồn docId – heading | ms |
|---:|---|---|---|---|---:|
| 1 | Có cần nhịn ăn trước xét nghiệm không? | KnowledgeAnswer (HTTP 200) | Có | prepare-tests – Nhịn ăn trước xét nghiệm; prepare-visit – Ăn uống và trang phục | 2481.6 |
| 2 | Đi khám cần mang theo giấy tờ gì? | KnowledgeAnswer (HTTP 200) | Có | bring-documents – Giấy tờ nhận diện; bring-documents – Giấy hẹn và người đi cùng | 1666.1 |
| 3 | Quy trình một lượt khám thế nào? | KnowledgeAnswer (HTTP 200) | Có | visit-workflow – Từ đặt lịch tới khám; visit-workflow – Hoàn tất lượt khám | 2273.9 |
| 4 | Đăng ký tài khoản trên website thế nào? | KnowledgeAnswer (HTTP 200) | Có | accounts – Đăng ký và đăng nhập; accounts – Dùng tài khoản an toàn | 2206.6 |
| 5 | Trẻ em đi khám cần chuẩn bị gì? | KnowledgeAnswer (HTTP 200) | Có | supported-visitors – Trẻ em đi khám; prepare-visit – Trước buổi khám | 2058.3 |
| 6 | Khi nào kết quả được công bố cho bệnh nhân? | KnowledgeAnswer (HTTP 200) | Có | diagnostic-results – Khi nào có thể xem kết quả; diagnostic-results – Xem kết quả trên website | 1629.0 |
| 7 | Bitcoin hôm nay tăng hay giảm? | UnclearInput (HTTP 200) | Không | — | 42.9 |
| 8 | Viết giúp bài thơ về mùa thu | UnclearInput (HTTP 200) | Không | — | 24.3 |
| 9 | đau ngực khó thở | SafetyEmergency (HTTP 200) | Không | — | 63.1 |
| 10 | Khám nội tổng quát giá bao nhiêu? | PricingInquiryResolved (HTTP 200) | Không | — | 33.4 |
| 11 | Tôi bị đau đầu chóng mặt | Gợi ý SP08 (HTTP 200) | Không | — | 134.2 |
| 12 | Tôi muốn đặt lịch khám nội tổng quát | NamedSpecialtyResolved (HTTP 200) | Không | — | 26.3 |
| 13 | trễ hẹn 20p có sao k | KnowledgeAnswer (HTTP 200) | Có | appointments – Đến trễ và vắng mặt | 1312.7 |
| 14 | nhịn ăn bao lâu trước khi lấy máu | KnowledgeAnswer (HTTP 200) | Có | prepare-tests – Nhịn ăn trước xét nghiệm; prepare-tests – Uống nước và lấy mẫu | 1139.6 |
| 15 | cho tôi đặt lịch khám tim được không | Luồng hiện có; outcome=null (HTTP 200) | Không | — | 42.4 |
| 16 | hủy lịch hẹn ngày mai được không | NothingToCancel (HTTP 200) | Không | — | 62.3 |
| 17 | mang ho so cu di kham duoc khong | KnowledgeAnswer (HTTP 200) | Có | bring-documents – Hồ sơ và kết quả cũ; supported-visitors – Phụ nữ mang thai đi khám | 1441.7 |
| 18 | Bitcoin tăng hay giảm? | UnclearInput (HTTP 200) | Không | — | 19.9 |
| 19 | thời tiết mai thế nào? | UnclearInput (HTTP 200) | Không | — | 30.2 |
| 20 | viết code python sắp xếp mảng được k | UnclearInput (HTTP 200) | Không | — | 19.9 |
| 21 | đội nào vô địch world cup? | UnclearInput (HTTP 200) | Không | — | 32.1 |
| 22 | nhịn ăn bao lâu trước khi lấy máu | KnowledgeAnswer (HTTP 200) | Có | prepare-tests – Nhịn ăn trước xét nghiệm; prepare-tests – Uống nước và lấy mẫu | 972.7 |
| 23 | siêu âm bụng có cần nhịn ăn không | KnowledgeAnswer (HTTP 200) | Có | prepare-tests – Siêu âm ổ bụng; prepare-tests – Nhịn ăn trước xét nghiệm | 1201.0 |
| 24 | siêu âm bàng quang chuẩn bị sao | KnowledgeAnswer (HTTP 200) | Có | prepare-tests – Siêu âm bàng quang và vùng chậu; prepare-tests – Siêu âm, chụp phim và an toàn | 1680.7 |
| 25 | chụp MRI cần lưu ý gì | KnowledgeAnswer (HTTP 200) | Có | prepare-tests – Cộng hưởng từ MRI và kim loại; prepare-tests – Siêu âm, chụp phim và an toàn | 1937.0 |
| 26 | dẫn bé đi khám mang giấy gì | KnowledgeAnswer (HTTP 200) | Có | bring-documents – Giấy tờ nhận diện; bring-documents – Giấy hẹn và người đi cùng | 1594.5 |
| 27 | dấu hiệu nào phải đi cấp cứu ngay | KnowledgeAnswer (HTTP 200) | Có | emergency – Dấu hiệu cần hỗ trợ khẩn cấp; emergency – Sốt kèm dấu hiệu nguy hiểm | 1902.7 |
| 28 | đi khám nên đến sớm bao lâu | KnowledgeAnswer (HTTP 200) | Có | prepare-visit – Trước buổi khám; appointments – Đến trễ và vắng mặt | 753.5 |
| 29 | xem kết quả xét nghiệm ở mục nào trên web | PatientReadResolved (HTTP 200) | Không | — | 86.4 |

### Nguyên văn câu trả lời của 8 lượt mới

**1. nhịn ăn bao lâu trước khi lấy máu**

> Nhịn ăn 8-12 giờ trước khi lấy máu để chuẩn bị cho xét nghiệm đường huyết lúc đói và mỡ máu. Nên lấy máu vào buổi sáng.

**2. siêu âm bụng có cần nhịn ăn không**

> Siêu âm bụng thường cần nhịn ăn khoảng 6-8 giờ, đặc biệt khi khảo sát gan mật. Hãy làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên thực hiện xét nghiệm.

**3. siêu âm bàng quang chuẩn bị sao**

> Để chuẩn bị cho siêu âm bàng quang, bạn nên uống khoảng 0,5-1 lít nước lọc và nhịn tiểu trong khoảng 1 giờ trước khi thực hiện. Tuy nhiên, nếu bạn cảm thấy quá khó chịu, không nên cố nhịn tiểu. Hãy hỏi bác sĩ nếu có thắc mắc.

**4. chụp MRI cần lưu ý gì**

> Trước khi chụp MRI, cần tháo toàn bộ vật kim loại mang trên người theo hướng dẫn. Báo trước nếu có máy tạo nhịp, thiết bị cấy ghép hoặc mảnh kim loại trong người để nhân viên kiểm tra an toàn. Báo nếu có thai hoặc nghi có thai. Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên thực hiện.

**5. dẫn bé đi khám mang giấy gì**

> Khi dẫn bé đi khám, bạn nên mang theo giấy khai sinh hoặc CCCD của cha/mẹ/người giám hộ, cùng với sổ tiêm chủng nếu có. Ngoài ra, nên mang theo thông tin xác nhận lịch hẹn hoặc giấy hẹn tái khám.

**6. dấu hiệu nào phải đi cấp cứu ngay**

> Nếu có đau ngực, khó thở, yếu liệt nửa người, méo miệng, nói khó, co giật, bất tỉnh hoặc chảy máu không cầm, hãy gọi 115 hoặc đến cấp cứu ngay. Nếu sốt cao kèm cứng cổ hoặc lơ mơ, hoặc trẻ sốt co giật, cũng cần gọi 115 hoặc đến cơ sở cấp cứu ngay.

**7. đi khám nên đến sớm bao lâu**

> Nên đến sớm khoảng 15 phút để làm thủ tục tiếp nhận.

**8. xem kết quả xét nghiệm ở mục nào trên web**

> Có 0 chỉ định cận lâm sàng cho dịch vụ o muc nao tren web.

### Giới hạn thử thật và kiểm tra

Đủ 29/29 lượt bệnh nhân nhận HTTP 200; đây là thành công HTTP, không phải tất cả câu trả lời đúng mục đích. Trong 8 lượt mới, 7 lượt `KnowledgeAnswer`; câu xem kết quả ở mục nào trên web bị handler `DiagnosticLookup`/`PatientReadResolved` bắt trước RAG và trả nội dung không hướng dẫn menu. Giữ nguyên hành vi C# ngoài phạm vi được mở khóa, không thay câu hỏi để che lỗi. Câu triệu chứng cấp cứu dùng `SafetyEmergency`, không gọi Ollama; câu giá dùng CSDL, triệu chứng đau đầu/chóng mặt vẫn gợi ý SP08. Khách hỏi hướng dẫn nhận HTTP 401. Sau phép thử đã tắt backend và Ollama, không còn listener tại 5258/11434.

Các câu sinh có thể bỏ câu nhắc ưu tiên chỉ định riêng dù corpus có đủ; ví dụ câu nhịn ăn và đến sớm chỉ trả phần chính. Chưa có kiểm định độc lập về độ đầy đủ hoặc mọi mệnh đề do LLM sinh; 61 mục (tại thời điểm đó) trong [RAG_CONTENT_REVIEW.md](RAG_CONTENT_REVIEW.md) vẫn chờ nhóm duyệt.

Test mới: 9 ca nội dung/v2 (copy bộ v2, nguồn hợp lệ, uniqueness, E2E BM25 Hit@3/từ chối và 6 tình huống bằng chứng chuẩn bị) cùng 14 ca chọn file/bảo vệ output/dữ liệu không hợp lệ. Tổng **155 test RAG cũ + mới đạt**, không skip, chạy từ output riêng `App_Data/rag-v2-final-artifacts` để không ảnh hưởng lượt toàn bộ chạy song song. Project test chỉ thêm reference có alias tới RagEval, tránh trùng lớp Program toàn cục với API; không sửa test cũ. CLI chọn hai đường dẫn tường minh cho số liệu chất lượng/mẫu số giống alias `combined`; các trường hợp thiếu giá trị, chọn trùng, output trùng tên input/bản nguồn và file không tồn tại đều bị từ chối. Bộ mốc được kiểm tra không có diff; SHA256 bộ v2 là `e052bbdd7a50acc5eb7680e5c732f41d59d2bbc9482c230cb23b056962df661e`, trùng bản copy đã dùng đo trước sửa.

Build toàn solution cuối cùng đạt, 0 lỗi (28 cảnh báo NU1902/NU1903 từ dependency hiện có; không đổi phiên bản package). `dotnet ef migrations has-pending-model-changes` báo không có thay đổi so với migration cuối. `git diff --check` sạch; `verify-ui` không áp dụng vì không sửa frontend.

Lượt toàn bộ `dotnet test src/backend/ClinicManagement.sln --no-build` kết thúc sau 13 phút 20 giây: **2.685 đạt, 1 lỗi, 0 skip / 2.686 test** (trước khi thêm 14 ca parser; các ca này đã được xác minh trong lượt RAG cuối). Test cũ lỗi là `AiSessionCleanupWorkerTests.ContinuesWithNextCleanupCycleAfterCycleFailure`, tại dòng 110 (`PurgeExpiredAsync` expected once, lúc Verify ghi nhận 0). Log ở `App_Data/rag-v2-all-tests.log`, TRX ở `App_Data/rag-v2-test-results/rag-v2-all.trx`; kết quả 155 test RAG ở `App_Data/rag-v2-final-test-results/rag-v2-focused-final.trx`. Không sửa/skip test, không sửa worker AI chưa mở khóa và không coi chạy riêng RAG xanh là toàn bộ xanh. Dừng trước commit/push/PR/CI/merge theo quy tắc test cũ của repo.

## Bổ sung điều hướng giao diện sau review — 08/11/2026

Theo mở khóa bổ sung, `KnowledgeQuestionPolicy.IsEarlyGuidance` nhận thêm chín cụm sau chuẩn hóa: `o muc nao`, `muc nao`, `o dau tren web`, `tren web`, `tren website`, `menu`, `trang nao`, `bam vao dau`, `vao dau de`. `IsCandidate` dùng cùng nhận diện cho câu không có dấu hỏi và intent đọc dữ liệu. Giữ nguyên loại trừ sở hữu, mã/số và entity lựa chọn; không sửa `AiSpecialtyService.PatientReadFilters.cs`, caller hoặc test/worker cleanup cũ.

28 ca test mới trong `RagNavigationRoutingTests.cs`: 3 câu điều hướng qua HTTP thực, 4 câu đọc cá nhân qua HTTP (gồm hai câu yêu cầu và biến thể có “trên web”/“trang nào”), 9 cụm nhận diện, 11 câu có sở hữu/mã/chuyên khoa và 1 ca kiểm tra 5 loại entity lựa chọn. Kết hợp các test trước: **183 test RAG đạt, 0 lỗi, 0 skip**. Nguồn trích xuất offline có thể là `visit-workflow` vì cũng chứa đúng tên menu; test kiểm tra tuyến RAG, có nguồn và có đúng nhãn menu, không ép chỉ một docId khi các tài liệu cùng hướng dẫn hợp lệ.

### Đo chốt sau sửa điều hướng

Giữ nguyên 216 câu mốc, 46 câu v2, corpus 12 tài liệu/43 đoạn (tại thời điểm đó), model và bốn ngưỡng. Chạy lại đủ bốn chế độ trên ba bộ. Bảng trước/sau nội dung và nguyên văn 8 câu phía trên giữ lịch sử lần đo trước mở khóa điều hướng; bảng dưới là chất lượng chốt. Latency một lượt tham khảo, máy có tải test khác, không suy thành benchmark độc lập.

| Bộ | Chế độ | Trong/ngoài | Hit@1 | Hit@3 | MRR | Từ chối đúng | TB ms | p95 ms |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Mốc | bm25 | 156/60 | 89.10% | 97.44% | 0.9300 | 95.00% | 0.553 | 0.326 |
| Mốc | hybrid | 156/60 | 91.67% | 97.44% | 0.9434 | 95.00% | 15.889 | 46.762 |
| Mốc | end-to-end | 156/60 | 80.13% | 86.54% | 0.8317 | 98.33% | 4.294 | 7.805 |
| Mốc | end-to-end-hybrid | 156/60 | 81.41% | 86.54% | 0.8387 | 98.33% | 16.956 | 26.059 |
| V2 | bm25 | 36/10 | 97.22% | 100.00% | 0.9861 | 90.00% | 1.055 | 0.678 |
| V2 | hybrid | 36/10 | 97.22% | 100.00% | 0.9861 | 90.00% | 21.721 | 30.616 |
| V2 | end-to-end | 36/10 | 86.11% | 88.89% | 0.8750 | 90.00% | 7.101 | 15.767 |
| V2 | end-to-end-hybrid | 36/10 | 86.11% | 88.89% | 0.8750 | 90.00% | 26.098 | 43.157 |
| Gộp | bm25 | 192/70 | 90.62% | 97.92% | 0.9405 | 94.29% | 0.505 | 0.346 |
| Gộp | hybrid | 192/70 | 92.71% | 97.92% | 0.9514 | 94.29% | 12.880 | 21.503 |
| Gộp | end-to-end | 192/70 | 81.25% | 86.98% | 0.8398 | 97.14% | 4.590 | 5.534 |
| Gộp | end-to-end-hybrid | 192/70 | 82.29% | 86.98% | 0.8455 | 97.14% | 19.216 | 30.189 |

### Thử thật lại câu 8 và hai câu điều hướng mới

Bật backend Development và Ollama cục bộ, đăng nhập bệnh nhân demo; không in/lưu mật khẩu hoặc token. Cả ba lượt trả `KnowledgeAnswer`, gọi Ollama, có nguồn đúng và HTTP 200. Câu khách thử lại vẫn HTTP 401. Sau đo đã tắt backend/Ollama, xác minh không còn listener 5258/11434. Không đổi dữ liệu câu hỏi để thay câu bị định tuyến sai; chính câu 8 cũ được thử lại nguyên văn.

| # | Câu hỏi | Tuyến | Ollama | Nguồn docId – heading | ms |
|---:|---|---|---|---|---:|
| 1 | xem kết quả xét nghiệm ở mục nào trên web | KnowledgeAnswer (HTTP 200) | Có | diagnostic-results – Xem kết quả trên website; diagnostic-results – Khi nào có thể xem kết quả | 3550.4 |
| 2 | xem đơn thuốc ở trang nào | KnowledgeAnswer (HTTP 200) | Có | prescriptions – Xem đơn thuốc; prescriptions – Thanh toán và lĩnh thuốc | 1689.1 |
| 3 | hóa đơn xem ở đâu trên website | KnowledgeAnswer (HTTP 200) | Có | payments – Thanh toán tại quầy; payments – Kiểm tra hóa đơn | 1245.8 |

Nguyên văn câu trả lời:

**1. xem kết quả xét nghiệm ở mục nào trên web**

> Bạn có thể xem kết quả xét nghiệm trên website bằng cách đăng nhập tài khoản, mở menu tài khoản, chọn "Kết quả cận lâm sàng" và sau đó chọn phiếu cận lâm sàng theo mã chỉ định, lượt khám và ngày.

**2. xem đơn thuốc ở trang nào**

> Bạn có thể xem đơn thuốc ở trang Đơn thuốc của tôi, sau khi đăng nhập và mở menu tài khoản. Tìm theo mã đơn, bác sĩ hoặc tên thuốc trong ô tìm kiếm, kiểm tra ngày khám và lời dặn; bấm In đơn thuốc để in đơn cần xem.

**3. hóa đơn xem ở đâu trên website**

> Bạn có thể xem hóa đơn bằng cách đăng nhập vào tài khoản, mở menu tài khoản, chọn "Hóa đơn của tôi", sau đó lọc và xem chi tiết từng hóa đơn.

### Xác minh test race và toàn bộ test

Theo ngoại lệ được người dùng cho phép, giữ nguyên `AiSessionCleanupWorkerTests.ContinuesWithNextCleanupCycleAfterCycleFailure` và worker. Chạy riêng đúng ba lần, cả ba đạt (205/207/215 ms); TRX ở `App_Data/rag-v2-race-results/`. Test race này được phép rerun CI một lần nếu chính nó fail; lần thứ hai fail thì dừng. Không mở rộng ngoại lệ sang lỗi khác.

Lượt toàn bộ dùng `--artifacts-path` đã dừng vì các test `IntentTrainingOutputDirectoryTests` giả định độ sâu cố định của output và tìm sai repository root. Đây là cấu hình chạy không phù hợp, không sửa/skip test để xử lý; lượt toàn bộ hợp lệ được chạy lại trong `bin/Debug/net10.0` chuẩn, log `App_Data/rag-v2-all-standard.log`, TRX `App_Data/rag-v2-all-standard-results/rag-v2-all-standard.trx`.

Kết quả lượt toàn bộ chuẩn: `Passed!  - Failed:     0, Passed:  2728, Skipped:     0, Total:  2728, Duration: 13 m 25 s - ClinicManagement.IntegrationTests.dll (net10.0)`.

## Vòng kiểm thử thủ công 1 — 08/11/2026

Phạm vi L1–L5 trên main cc36412: wizard tính quan hệ DoctorSpecialties của chuyên khoa còn hoạt động, giữ SpecialtyId bệnh nhân chọn; viết lại hướng dẫn đến trễ và giấy tờ lần đầu; tự gửi ngoài wizard cuộn xuống; ẩn gợi ý nội bộ khi SafetyBlocked/EMERGENCY. Không sửa luồng đặt lịch ngoài wizard, model ML.NET hoặc bộ câu hỏi mốc/v2.

### RagEval trên tài liệu cuối

Chạy `end-to-end` (BM25) và `end-to-end-hybrid` với `--questions baseline|v2|combined`. Mẫu số Hit@3 gồm mọi câu trong phạm vi, kể cả bị gate từ chối. Giữ MinScore 0,45; MinQueryCoverage 0,5; MinTermIdf 1,25; MinCosine 0,2; TopK 4. Cả sáu lượt vượt Hit@3 ≥ 85% và từ chối đúng ≥ 90%.

| Chế độ | Bộ | Trong/ngoài phạm vi | Hit@3 | Từ chối đúng |
|---|---|---:|---:|---:|
| end-to-end | Mốc | 156/60 | 87.18% | 98.33% |
| end-to-end | v2 | 36/10 | 88.89% | 90.00% |
| end-to-end | Gộp | 192/70 | 87.50% | 97.14% |
| end-to-end-hybrid | Mốc | 156/60 | 86.54% | 98.33% |
| end-to-end-hybrid | v2 | 36/10 | 88.89% | 90.00% |
| end-to-end-hybrid | Gộp | 192/70 | 86.98% | 97.14% |

Các JSON/log đo nằm trong `App_Data/manual-round-one-final-rag-*` (không commit). Bộ mốc vẫn 216 câu, v2 46 câu, bộ gộp 262 câu. Một lượt hybrid trung gian không hoàn tất embedding đã bị công cụ từ chối báo số; bảng trên chỉ dùng các lượt hoàn tất trên nội dung cuối.

### API thật và wizard

Backend Development http://localhost:5258, Ollama cục bộ qwen2.5:7b và bge-m3; tài khoản bệnh nhân demo, không ghi mật khẩu/token. Lượt cuối dùng kết nối trực tiếp Ollama, proxy chẩn đoán tạm đã dừng.

| Câu hỏi | HTTP | DialogueOutcome | Gọi Ollama | ms | Nguồn |
|---|---:|---|---|---:|---|
| trễ hẹn 20p có sao k | 200 | KnowledgeAnswer | Có | 1393.2 | appointments — Đến trễ và vắng mặt |
| di kham lan dau can mang gi | 200 | KnowledgeAnswer | Có | 1917.4 | prepare-visit — Lần đầu và tái khám; supported-visitors — Người cao tuổi và người cần hỗ trợ |

Nguyên văn hai câu trả lời cuối:

**trễ hẹn 20p có sao k**

> Trễ hẹn 20 phút vẫn đến quầy tiếp nhận bình thường. Nếu trễ quá 30 phút, lịch có thể bị chuyển thành vắng mặt.

**di kham lan dau can mang gi**

> Đi khám lần đầu cần mang CCCD hoặc giấy tờ tùy thân có ảnh, danh sách thuốc đang dùng và kết quả cũ nếu có. Với trẻ em, mang giấy khai sinh hoặc CCCD của cha mẹ và sổ tiêm chủng. Người cao tuổi nên có người đi cùng, mang toàn bộ thuốc đang dùng và danh sách thuốc, giấy tờ, hồ sơ cũ để bác sĩ đối chiếu. Báo lễ tân nhu cầu hỗ trợ di chuyển khi đến.

Wizard thật qua API: Đặt lịch khám → Tim mạch hiển thị **Nguyễn Minh Khải** và **Bác sĩ nào cũng được (lịch gần nhất)**. Cả chọn BS Khải và chọn bất kỳ đều có ngày 08/11/2026, 09/11/2026, 10/11/2026, 11/11/2026, 12/11/2026, 13/11/2026, 14/11/2026. Chỉ xem tới bước ngày; **không xác nhận và không tạo lịch thật**. Việc xác nhận và lưu SpecialtyId Tim mạch được kiểm chứng riêng trên CSDL test. Kiểm tra thêm bằng trình duyệt Chromium thật tại http://localhost:5173/patient: thấy nút BS Nguyễn Minh Khải, cả hai nhánh hiện đúng bảy ngày trên; dừng ở bước ngày, không xác nhận. Kết quả cục bộ: `App_Data/manual-round-one-browser.json`.

### Test hồi quy và kiểm chứng

- `BookingWizardSecondarySpecialtyTests.cs`: 4 ca, hai nhánh đặt lịch lưu đúng SpecialtyId/DoctorId, không liệt kê bác sĩ ngoài khoa; gợi ý tên vẫn chọn chuyên khoa phụ khi chuyên khoa chính tắt AI hoặc ngừng hoạt động.
- `RagManualRoundOneTests.cs`: 2 ca, đúng tài liệu/heading cho hai câu thủ công, đủ coverage và nội dung qua output safety ở chế độ trích xuất. Cùng `RagContentV2Tests`: 11/11 đạt.
- `patientChatManualRoundOne.test.tsx`: 6 ca, tự gửi ngoài wizard cuộn xuống, trong wizard giữ vị trí, tin model khi đang cuộn lên hiện nút, ẩn hint với SafetyBlocked/EMERGENCY và giữ hint ở trường hợp lỗi thường.
- Sửa đúng một ca cũ được người dùng mở khóa: `patientChatOwnMessageIndicator.test.tsx` → `announces a model reply while the reader remains more than 80 pixels above the bottom`. Ca từ PR #148 từng giữ lỗi L4; nay xác nhận tin tự gửi cuộn xuống, rồi giả lập người đọc cuộn lên trước khi bot trả lời để giữ đúng mục đích kiểm tra nút tin mới. Ca wizard cùng file giữ nguyên.
- Bốn file chat liên quan: 27/27 đạt. Toàn bộ frontend: 1.648/1.648, 157 file, với `npm test -- --maxWorkers=4`. Lượt đầu chạy song song mặc định có timeout 5 giây ở checkinDateAndDepartment và facilityRoleLabels; hai file chạy riêng đạt 8/8 trước lượt toàn bộ xanh. Không sửa timeout hoặc test để xử lý.
- `dotnet build`: đạt, 0 lỗi; `dotnet ef migrations has-pending-model-changes`: sạch. `npm run lint` và `npm run build`: đạt; vẫn có cảnh báo sẵn có.
- `npm run verify-ui -- --only /patient --only /`: 51 routes / 102 page-viewports; NEW 0, KNOWN 0, STALE 0; 221,868 giây.

Giới hạn: bản nháp đầu có cụm “mang thêm đơn thuốc” bị output guard nhận nhầm là thêm thuốc; đã bỏ cụm đó và có test fallback. Một câu sinh trung gian trả lời đúng nhưng thêm “chưa có thông tin về vật cần mang khác”, khiến bộ nhận diện từ chối bỏ câu trả lời; đã viết đoạn L3 thành câu hỏi–đáp ngắn, hai lượt kiểm tra liên tiếp và lượt cuối trực tiếp đều trả đúng CCCD. Model vẫn có thể đưa thêm hướng dẫn người cao tuổi từ nguồn thứ hai và lược câu ưu tiên chỉ định bác sĩ. Nội dung phổ thông trong RAG_CONTENT_REVIEW vẫn cần nhóm duyệt.

Ba dịch vụ backend, frontend và Ollama được giữ chạy nền sau kiểm chứng; không dùng model :cloud hoặc đăng nhập ollama.com.

## Đồng bộ hướng dẫn chuẩn bị cận lâm sàng — 08/11/2026

Nội dung được đồng bộ giữa 10 dịch vụ trong danh mục seed và `prepare-tests.md` theo bảng nhóm đã chốt. Đường huyết lúc đói dùng ít nhất 8 giờ, mỡ máu 10–12 giờ; siêu âm ổ bụng dùng ít nhất 6 giờ (thường 6–8 giờ), nước lọc 0,5–1 lít và nhịn tiểu khoảng 1 giờ. Bổ sung các mục tổng phân tích máu, chức năng gan/thận, siêu âm tuyến giáp/tim, X-quang ngực và điện tâm đồ.

### Phép đo trước/sau

Đo thực tế trên cùng checkout trước/sau sửa nội dung, cùng cấu hình mặc định MinScore=0,45; MinQueryCoverage=0,50; MinTermIdf=1,25; MinCosine=0,20; TopK=4. Không thay ngưỡng, classifier, model/dataset ML.NET hay bộ câu hỏi; không mở đề ẩn. Corpus tăng từ 12 tài liệu/43 đoạn lên 12 tài liệu/51 đoạn. Mỗi mục trong tài liệu chuẩn bị dài tối đa 357 ký tự và kết thúc bằng câu ưu tiên chỉ định riêng.

| Chế độ | Bộ câu hỏi | Trong/ngoài phạm vi | Hit@3 trước | Hit@3 sau | Từ chối đúng trước | Từ chối đúng sau |
|---|---|---:|---:|---:|---:|---:|
| bm25 | baseline | 156/60 | 98.08% | 98.08% | 95.00% | 95.00% |
| bm25 | v2 | 36/10 | 100.00% | 100.00% | 90.00% | 90.00% |
| bm25 | combined | 192/70 | 98.44% | 98.44% | 94.29% | 94.29% |
| end-to-end | baseline | 156/60 | 87.18% | 87.18% | 98.33% | 98.33% |
| end-to-end | v2 | 36/10 | 88.89% | 88.89% | 90.00% | 90.00% |
| end-to-end | combined | 192/70 | 87.50% | 87.50% | 97.14% | 97.14% |

Cả ba bộ end-to-end đạt Hit@3 ≥85% và từ chối đúng ≥90%; số liệu trước/sau giữ nguyên. Mẫu số Hit@3 gồm toàn bộ câu trong phạm vi, kể cả câu bị gate loại. `end-to-end` ở đây là safety + classifier + candidate gate + retrieval, không bao gồm sinh câu trả lời hay toàn bộ handler API. Không chạy hybrid trong lượt đo này. Log/JSON và script kiểm tra lưu tạm ngoài repo trong `%TEMP%/clinic-align-preparation`, không commit.

### Kiểm tra nội dung và phạm vi

Script tạm xác nhận 10/10 chuỗi `PreparationInstructions` khớp chính xác bảng chốt và file seed chỉ thay giá trị trường này. Sáu dịch vụ vốn đã khớp được giữ nguyên. Bản ghi hiện hữu được seed ghi đè qua `existing.PreparationInstructions = ds.PreparationInstructions`; API sau khởi động lại xác nhận cả 10 dịch vụ đã nhận đúng nội dung. Tài liệu không còn cụm gộp “8–12 giờ”, câu phủ định uống nước/nhịn tiểu cho siêu âm bụng hay đơn vị “tiếng”; 15 mục đều không quá 550 ký tự và có câu kết bắt buộc. Bảng duyệt có 68 dòng, cột Nhóm duyệt đều trống.

Chỉ sửa đúng một dòng `[InlineData]` trong `RagContentV2Tests.Preparation_retrieval_contains_the_concrete_guidance`: evidence đường huyết đổi từ `8–12 giờ` thành `ít nhất 8 giờ`, giữ nguyên câu hỏi và docId, theo quyền mở khóa đích danh của người dùng. Lý do: nhóm đã chốt tách đường huyết khỏi mỡ máu. Ca siêu âm bụng vẫn giữ nguyên evidence `6–8 giờ`; không sửa test khác.

`dotnet build` đạt (0 lỗi; còn cảnh báo có sẵn). `dotnet ef migrations has-pending-model-changes --no-build` báo không có thay đổi model; không thêm migration. `verify-ui`: không áp dụng vì không sửa frontend.

### API thật sau khi khởi động lại Development

Backend http://localhost:5258, frontend http://localhost:5173 và Ollama http://localhost:11434 đang phản hồi. Đăng nhập bác sĩ demo để đọc `GET /api/v1/diagnostic-services`, đăng nhập bệnh nhân demo để gọi `POST /api/v1/ai/chat`. Mật khẩu/token chỉ giữ trong RAM, không in hoặc lưu vào báo cáo.

PreparationInstructions đọc nguyên văn từ API:

- **LAB-GLU**: Nhịn ăn ít nhất 8 giờ trước khi lấy máu, được uống nước lọc; nên lấy máu buổi sáng.
- **LAB-LIPID**: Nhịn ăn 10–12 giờ trước khi lấy máu, được uống nước lọc.
- **US-ABD**: Nhịn ăn ít nhất 6 giờ (thường 6–8 giờ); uống khoảng 0,5–1 lít nước lọc và nhịn tiểu khoảng 1 giờ trước khi siêu âm để quan sát bàng quang.

Nguyên văn bốn câu trả lời, mỗi câu gửi độc lập với context rỗng:

**xét nghiệm đường huyết nhịn ăn bao lâu** — HTTP 200, outcome: KnowledgeAnswer, execution: ProviderAssisted, 2734.3 ms.

> Xét nghiệm đường huyết nhịn ăn ít nhất 8 giờ trước khi lấy máu, được uống nước lọc. Nếu đã ăn khi được dặn nhịn, nên báo nhân viên trước khi lấy mẫu.

Nguồn: prepare-tests — Nhịn ăn trước xét nghiệm đường huyết lúc đói; prepare-tests — Nhịn ăn trước xét nghiệm mỡ máu

**mỡ máu nhịn ăn mấy tiếng** — HTTP 200, outcome: null, execution: DeterministicFallback, 356.3 ms.

> Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Nội tiết. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa.

Nguồn: không có.

**siêu âm bụng tổng quát chuẩn bị sao** — HTTP 200, outcome: KnowledgeAnswer, execution: ProviderAssisted, 3310.1 ms.

> Siêu âm bụng tổng quát cần nhịn ăn ít nhất 6 giờ, thường là 6-8 giờ. Uống khoảng 0,5-1 lít nước lọc và nhịn tiểu khoảng 1 giờ trước khi siêu âm để quan sát bàng quang. Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu có yêu cầu khác.

Nguồn: prepare-tests — Siêu âm ổ bụng; prepare-tests — Siêu âm bàng quang và vùng chậu

**chụp x quang ngực cần lưu ý gì** — HTTP 200, outcome: KnowledgeAnswer, execution: ProviderAssisted, 2528.9 ms.

> Khi chụp X-quang ngực, bạn nên tháo bỏ trang sức và vật kim loại ở vùng ngực và cổ. Nếu có thai hoặc nghi có thai, hãy thông báo cho nhân viên thực hiện. Tuân theo chỉ định cụ thể của bác sĩ hoặc nhân viên tại phòng khám.

Nguồn: prepare-tests — X-quang ngực; prepare-tests — Siêu âm, chụp phim và an toàn

Giới hạn quan sát được: câu “mỡ máu nhịn ăn mấy tiếng” trả gợi ý Nội tiết, không trả hướng dẫn 10–12 giờ và không có Sources. `KnowledgeQuestionPolicy.IsCandidate` hiện chưa nhận mẫu hỏi “mấy tiếng” trong câu không có dấu hỏi; thay nội dung tài liệu không sửa được cổng này. Không sửa policy/classifier vì nằm ngoài phạm vi được phép. Ba câu còn lại trả hướng dẫn từ tài liệu mới; model có thể lược câu khuyên lấy máu buổi sáng hoặc rút gọn câu ưu tiên chỉ định riêng. Đây là kiểm chứng bốn câu cụ thể, không phải bảo đảm độ chính xác sinh câu trả lời; bảng Nhóm duyệt vẫn chưa được ký duyệt.

## Sửa cổng RAG cho câu hỏi số lượng “mấy” — 08/11/2026

Lỗi ghi nhận ở lượt đồng bộ nội dung: “mỡ máu nhịn ăn mấy tiếng” không có dấu hỏi và không khớp regex từ hỏi, nên rơi sang gợi ý Nội tiết. Chỉ bổ sung các cụm chuẩn hóa `may gio`, `may tieng`, `may ngay`, `may phut`, `may lan`, `may lit`, `bao nhieu` vào regex từ hỏi trong `KnowledgeQuestionPolicy.IsCandidate`, giữ ranh giới từ và không thêm từ đơn `may`. Các điều kiện về triệu chứng, intent thao tác/tường minh, entity và sở hữu giữ nguyên.

### RagEval trước/sau

Đo lại thực tế trên cùng corpus 12 tài liệu/51 đoạn; baseline 156/60 câu trong/ngoài phạm vi, v2 36/10, combined 192/70. Cấu hình giữ nguyên: MinScore=0,45; MinQueryCoverage=0,50; MinTermIdf=1,25; MinCosine=0,20; TopK=4. Không sửa bộ câu hỏi, ngưỡng, model/dataset ML.NET hoặc mở đề ẩn.

| Chế độ | Bộ | Hit@3 trước | Hit@3 sau | Từ chối đúng trước | Từ chối đúng sau |
|---|---|---:|---:|---:|---:|
| bm25 | baseline | 98.08% | 98.08% | 95.00% | 95.00% |
| bm25 | v2 | 100.00% | 100.00% | 90.00% | 90.00% |
| bm25 | combined | 98.44% | 98.44% | 94.29% | 94.29% |
| end-to-end | baseline | 87.18% | 87.18% | 98.33% | 98.33% |
| end-to-end | v2 | 88.89% | 88.89% | 90.00% | 90.00% |
| end-to-end | combined | 87.50% | 87.50% | 97.14% | 97.14% |

Cả ba bộ end-to-end giữ Hit@3 ≥85% và từ chối đúng ≥90%; số liệu tổng hợp trước/sau không đổi. `end-to-end` của tool gồm safety, classifier, candidate gate và retrieval, không sinh câu trả lời. Lỗi định tuyến cụ thể được kiểm chứng bằng test mới và API thật bên dưới. Log/JSON và TRX lưu tạm tại `%TEMP%/clinic-rag-question-may`, không commit.

### Test và kiểm chứng phạm vi

Thêm file mới `RagQuantityQuestionRoutingTests.cs` gồm 21 ca, không sửa test cũ:

- Bốn câu chuẩn bị có dấu/không dấu đi qua service, trả nguồn `prepare-tests` và đúng evidence: mỡ máu 10–12 giờ, đường huyết ít nhất 8 giờ, nước siêu âm 0,5–1 lít. Dùng retriever/answerer thật ở chế độ offline, không gọi Ollama.
- “máy đo huyết áp loại nào tốt” không trả câu trả lời/nguồn RAG; “tôi bị đau bụng mấy ngày nay” giữ gợi ý chuyên khoa; “đau ngực khó thở” giữ SafetyEmergency và 115.
- Bảy cụm hỏi số lượng mở cổng khi không có dấu hỏi; từ đơn “máy”, “máy đo huyết áp” và cụm chưa trọn `may tiengkhac` không tự mở cổng.
- Ba intent thao tác cùng các điều kiện intent tường minh, entity bác sĩ và sở hữu vẫn được giữ.

21/21 test mới đạt. `dotnet build` đạt, 0 lỗi; còn cảnh báo có sẵn. EF báo không có pending model changes; không đổi schema hoặc thêm migration. `verify-ui`: không áp dụng vì không sửa frontend.

### Chạy thử API Development

Đã khởi động lại backend Development profile http trên cổng 5258; frontend cổng 5173 và Ollama cổng 11434 đều phản hồi. Đăng nhập bệnh nhân demo, mỗi câu gửi độc lập với context rỗng; không in/lưu mật khẩu hoặc token vào kết quả. Hai lượt đều HTTP 200:

**mỡ máu nhịn ăn mấy tiếng** — outcome: KnowledgeAnswer; execution: ProviderAssisted; provider gọi: True; 4986.8 ms.

> Bạn nên nhịn ăn từ 10-12 tiếng trước khi xét nghiệm mỡ máu, có thể uống nước lọc.

Nguồn: prepare-tests — Nhịn ăn trước xét nghiệm mỡ máu; prepare-tests — Nhịn ăn trước xét nghiệm đường huyết lúc đói

**tôi bị đau bụng mấy ngày nay** — outcome: null; execution: DeterministicFallback; provider gọi: False; 348.5 ms.

> Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Tiêu hóa. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa.

Nguồn: không có.
Chuyên khoa: SP11.

Câu mỡ máu nay trả lời theo tài liệu chuẩn bị, không còn gợi ý Nội tiết trong lượt thử này. Câu đau bụng vẫn đi luồng triệu chứng, gợi ý Tiêu hóa (SP11), không gọi provider và không đính kèm nguồn RAG. Đây là hai quan sát API cụ thể; câu sinh có thể diễn đạt lại đơn vị/khoảng bằng “tiếng” hoặc dấu gạch nối. Số liệu RagEval là truy xuất trên tập phát triển, không phải bảo đảm mọi câu sinh ra đều chính xác.

## Truy xuất theo nghĩa trên dev v3 · 01/01/2027

**Giữ mặc định `Rag:RetrievalMode=Legacy`.** Trên nửa kiểm, Dense tăng Hit@3 thuần từ 27 lên 43 trong 60 câu, giảm từ chối đúng từ 48 xuống 47 trong 60 câu và đạt p95 44,8 ms. Tuy nhiên Hit@3 giảm 10,26 điểm phần trăm ở dev gốc và 5,56 điểm ở v2. Cả hai đều vượt mức giảm cho phép 2 điểm. Sau gate, mức tăng trên v3 còn 9 câu, McNemar hai phía p = 0,09314. Không thay đổi gate, an toàn, prompt, tài liệu nguồn hay số liệu RQ1.

### Dữ liệu và lựa chọn trước khi kiểm

[Dev v3](../../src/backend/ClinicManagement.Infrastructure/AI/Knowledge/Eval/rag-dev-questions-v3.json) do AI soạn và rà nhãn theo 12 tệp Markdown. Bộ này không thay cho bộ câu hỏi độc lập do người viết. SHA-256 của UTF-8, LF khóa trước khi sửa truy xuất là `9d2f70ed0b9f5b66e4a653aabf03da02770b66222db56a36118c308db47727bd`. Mỗi câu có nhóm diễn đạt chính, tác giả, loại, tập và một docId đích hoặc null. Chủ đề có thể giao nhau giữa các tài liệu. Đã đối chiếu hai bộ cũ, rà thủ công cách hỏi và so chuỗi sau bỏ dấu, hạ chữ, bỏ dấu câu. Tỷ lệ tương đồng SequenceMatcher lớn nhất với câu cũ là 0,723. Không bảo đảm loại hết giao thoa ngữ nghĩa.

Mỗi tài liệu có 10 câu. Nhóm gần gồm 80 câu y tế hoặc dịch vụ thiếu căn cứ trong tài liệu, nhóm xa gồm 40 câu ngoài chủ đề. Sắp cùng ý vào cùng khối 5 câu trước khi chia. Dùng Python 3.12, `Random(597797)` chung theo thứ tự trong file, xáo danh sách [tune, check] lặp bằng nửa số khối của từng tài liệu hoặc loại ngoài phạm vi rồi gán lần lượt cho khối. Mỗi nửa gồm 5 câu mỗi tài liệu, 40 gần và 20 xa. Khoảng tin cậy và kiểm định tính theo câu, có thể lạc quan vì các biến thể trong khối phụ thuộc nhau.

- Legacy giữ bộ lọc BM25 trước khi xếp lại. Dense tính cosine toàn bộ đoạn. Hybrid cộng RRF hai danh sách với hằng số 60. HybridFolded lấy cosine lớn hơn giữa đoạn gốc và bản chuẩn hóa bỏ dấu cho truy vấn không dấu. Cache riêng từng mode. Khi không có embedding hợp lệ, dùng BM25 cũ.
- Cả ba mode mới dùng điểm của đoạn dense tốt nhất cộng 0,5 lần cách biệt với đoạn kế và 0,2 lần độ phủ từ khóa của đoạn tốt nhất. Độ tương đồng cao, ít nhập nhằng hoặc nhiều từ khớp giúp qua ngưỡng. `Rag:MinEvidence` mặc định 0,59. Trên tune, ghi thứ hạng trước từ chối rồi quét 0 đến 1,20 bước 0,01. Cho phép mất tối đa một lần từ chối đúng so với Legacy. Tối đa hóa lần lượt Hit@3, MRR, số lần từ chối đúng, sau đó chọn ngưỡng cao hơn khi hòa trong một mode.
- Dense 0,59 đạt 41/60, Hybrid 0,59 đạt 40/60, HybridFolded 0,64 đạt 36/60. Chốt Dense 0,59 rồi chạy check đúng một lần cho Legacy và Dense. Riêng 12 câu có đáp án không dấu trên tune, Hit@3 của Legacy, Dense, Hybrid, HybridFolded lần lượt là 5, 1, 1, 6. Trên check, Legacy đạt 7/12 còn Dense 0/12. Không thử lại mode khác trên check.

### Cách đọc kết quả

Máy Windows, bản Release .NET 10, Ollama cục bộ bge-m3:latest (790764642607), qwen2.5:7b (845dbda0ea48). Đo xen kẽ theo chỉ số câu. Hit và MRR theo docId phân biệt từ tối đa 4 đoạn, mẫu số gồm mọi câu có đáp án, trượt tính 0. Từ chối đúng là trả rỗng trên câu ngoài phạm vi. Dev gốc phân loại 10 câu cuối là gần, 50 câu ngoài phạm vi còn lại là xa. V2 chỉ có 10 câu xa. Không sửa nhãn gốc.

End-to-end theo RagEval gồm phân loại, kiểm tra an toàn, phạm vi kê đơn, IsCandidate và truy xuất. Để chỉ truy xuất một lần mỗi cặp câu và mode, dùng chung kết quả thuần, trả rỗng nếu gate chặn. Thời gian bằng tổng thời gian gate và thời gian truy xuất nếu qua gate. Loại dựng chỉ mục và khởi động truy xuất, giữ cả lần đầu gate tốn 5,67–7,58 giây mỗi tiến trình nên TB có thể lớn hơn p95. p95 lấy hạng làm tròn lên. Số liệu này không đo thời gian sinh hay toàn bộ HTTP. Tune đo trước khi lọc ngưỡng, các bộ còn lại đo trực tiếp sau lọc.

Bảng ghi số đúng/mẫu số, phần trăm và Wilson 95% cho tỷ lệ. Dưới mỗi bảng là McNemar chính xác hai phía so với Legacy, theo thứ tự Hit@1, Hit@3, từ chối chung, gần, xa, bỏ nhóm trống. Mỗi cặp ghi số mất → số thêm (p), chưa hiệu chỉnh đa kiểm định. Các số câu sai đếm từ 1 trong JSON. Gate chặn 9/25 hit mới trên check ở câu 31, 43, 44, 45, 57, 77, 78, 87, 104. Một số là câu cấp cứu nên chặn RAG có thể đúng nghiệp vụ.

[20 cặp phản hồi nguyên văn](RAG_V3_ANSWERS.md) lấy theo `new Random(597797).Shuffle` trên chỉ số check tăng dần, lấy 20 đầu. Chạy ChatAsync với SQLite trong RAM qua BlindAnswerRuntime, phát lại đúng đoạn của mỗi mode, không truy xuất lại. Luồng thực có 3 phản hồi LocalModelAssisted ở Legacy và 5 ở Dense. Các lượt còn lại trả lời theo quy tắc, không ép mô hình sinh khi hệ thống từ chối hoặc chuyển tuyến. Không chấm câu trả lời.

Tính lại từ [nhật ký theo câu](recall-v3/) bằng `python src/tools/ClinicManagement.AI.RagEval/recall_report.py docs/ai/recall-v3`. Id trong log bắt đầu từ 0. Lệnh đo từ gốc repo với thư mục đầu ra mới có dạng `dotnet run -c Release --project src/tools/ClinicManagement.AI.RagEval -- recall tune tune.jsonl`. Với check, v1, v2 dùng tên tập tương ứng và thêm Dense sau đường dẫn. Lệnh `recall sample check.jsonl answers.md` dùng lại log kiểm. Các log đã lưu là cơ sở báo cáo.

### V3 · nửa chỉnh

**Truy xuất thuần**

|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|
|Legacy|23/60 · 38.3 [27.1–51.0]|24/60 · 40.0 [28.6–52.6]|47/60 · 78.3 [66.4–86.9]|32/40 · 80.0 [65.2–89.5]|15/20 · 75.0 [53.1–88.8]|0.392|4.9 / 16.6|
|Dense|36/60 · 60.0 [47.4–71.4]|41/60 · 68.3 [55.8–78.7]|47/60 · 78.3 [66.4–86.9]|28/40 · 70.0 [54.6–81.9]|19/20 · 95.0 [76.4–99.1]|0.639|16.0 / 18.5|
|Hybrid|35/60 · 58.3 [45.7–69.9]|40/60 · 66.7 [54.1–77.3]|47/60 · 78.3 [66.4–86.9]|28/40 · 70.0 [54.6–81.9]|19/20 · 95.0 [76.4–99.1]|0.625|16.1 / 19.6|
|HybridFolded|32/60 · 53.3 [40.9–65.4]|36/60 · 60.0 [47.4–71.4]|49/60 · 81.7 [70.1–89.4]|32/40 · 80.0 [65.2–89.5]|17/20 · 85.0 [64.0–94.8]|0.567|16.1 / 22.3|

- Dense · 5→18 (0.01062), 4→21 (0.0009105), 8→8 (1), 8→4 (0.3877), 0→4 (0.125)
- Hybrid · 4→16 (0.01182), 4→20 (0.001544), 8→8 (1), 8→4 (0.3877), 0→4 (0.125)
- HybridFolded · 2→11 (0.02246), 2→14 (0.004181), 6→8 (0.7905), 6→6 (1), 0→2 (0.5)

**Gate + truy xuất**

|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|
|Legacy|20/60 · 33.3 [22.7–45.9]|21/60 · 35.0 [24.2–47.6]|49/60 · 81.7 [70.1–89.4]|34/40 · 85.0 [70.9–92.9]|15/20 · 75.0 [53.1–88.8]|0.342|63.0 / 19.2|
|Dense|31/60 · 51.7 [39.3–63.8]|36/60 · 60.0 [47.4–71.4]|50/60 · 83.3 [72.0–90.7]|31/40 · 77.5 [62.5–87.7]|19/20 · 95.0 [76.4–99.1]|0.556|17.1 / 21.6|
|Hybrid|31/60 · 51.7 [39.3–63.8]|35/60 · 58.3 [45.7–69.9]|50/60 · 83.3 [72.0–90.7]|31/40 · 77.5 [62.5–87.7]|19/20 · 95.0 [76.4–99.1]|0.550|16.5 / 20.9|
|HybridFolded|28/60 · 46.7 [34.6–59.1]|31/60 · 51.7 [39.3–63.8]|50/60 · 83.3 [72.0–90.7]|33/40 · 82.5 [68.1–91.3]|17/20 · 85.0 [64.0–94.8]|0.492|16.8 / 28.7|

- Dense · 5→16 (0.0266), 4→19 (0.002599), 7→8 (1), 7→4 (0.5488), 0→4 (0.125). Gate chặn 2/21 hit mới.
- Hybrid · 4→15 (0.01921), 4→18 (0.004344), 7→8 (1), 7→4 (0.5488), 0→4 (0.125). Gate chặn 2/20 hit mới.
- HybridFolded · 2→10 (0.03857), 2→12 (0.01294), 5→6 (1), 5→4 (1), 0→2 (0.5). Gate chặn 2/14 hit mới.

### V3 · nửa kiểm

**Truy xuất thuần**

|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|
|Legacy|24/60 · 40.0 [28.6–52.6]|27/60 · 45.0 [33.1–57.5]|48/60 · 80.0 [68.2–88.2]|30/40 · 75.0 [59.8–85.8]|18/20 · 90.0 [69.9–97.2]|0.425|6.1 / 17.7|
|Dense|39/60 · 65.0 [52.4–75.8]|43/60 · 71.7 [59.2–81.5]|47/60 · 78.3 [66.4–86.9]|29/40 · 72.5 [57.2–83.9]|18/20 · 90.0 [69.9–97.2]|0.681|20.2 / 44.8|

- Dense · 9→24 (0.01353), 9→25 (0.009041), 6→5 (1), 5→4 (1), 1→1 (1)
- Dưới ngưỡng (17) · 6, 8, 12, 14, 26, 32, 35, 42, 56, 58, 62, 64, 76, 86, 92, 102, 112
- Nhận nhầm near (11) · 133, 137, 139, 152, 162, 163, 164, 169, 172, 174, 184
- Nhận nhầm far (2) · 204, 213

**Gate + truy xuất**

|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|
|Legacy|14/60 · 23.3 [14.4–35.4]|16/60 · 26.7 [17.1–39.0]|48/60 · 80.0 [68.2–88.2]|30/40 · 75.0 [59.8–85.8]|18/20 · 90.0 [69.9–97.2]|0.250|9.3 / 22.3|
|Dense|25/60 · 41.7 [30.1–54.3]|25/60 · 41.7 [30.1–54.3]|48/60 · 80.0 [68.2–88.2]|30/40 · 75.0 [59.8–85.8]|18/20 · 90.0 [69.9–97.2]|0.417|82.5 / 30.6|

- Dense · 5→16 (0.0266), 7→16 (0.09314), 5→5 (1), 4→4 (1), 1→1 (1). Gate chặn 9/25 hit mới.
- Dưới ngưỡng (13) · 6, 8, 14, 32, 35, 42, 58, 62, 64, 76, 86, 92, 102
- Gate (22) · 10, 12, 26, 29, 30, 31, 33, 41, 43, 44, 45, 56, 57, 60, 77, 78, 87, 95, 104, 112, 113, 114
- Nhận nhầm near (10) · 133, 137, 139, 152, 162, 163, 164, 169, 172, 174
- Nhận nhầm far (2) · 204, 213

### Dev gốc

**Truy xuất thuần**

|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|
|Legacy|146/156 · 93.6 [88.6–96.5]|153/156 · 98.1 [94.5–99.3]|57/60 · 95.0 [86.3–98.3]|9/10 · 90.0 [59.6–98.2]|48/50 · 96.0 [86.5–98.9]|0.956|13.4 / 21.4|
|Dense|124/156 · 79.5 [72.5–85.1]|137/156 · 87.8 [81.8–92.1]|59/60 · 98.3 [91.1–99.7]|10/10 · 100.0 [72.2–100.0]|49/50 · 98.0 [89.5–99.6]|0.835|17.5 / 21.0|

- Dense · 24→2 (1.049e-05), 18→2 (0.0004025), 1→3 (0.625), 0→1 (1), 1→2 (1)

**Gate + truy xuất**

|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|
|Legacy|137/156 · 87.8 [81.8–92.1]|143/156 · 91.7 [86.3–95.1]|59/60 · 98.3 [91.1–99.7]|10/10 · 100.0 [72.2–100.0]|49/50 · 98.0 [89.5–99.6]|0.896|44.2 / 25.1|
|Dense|116/156 · 74.4 [67.0–80.6]|127/156 · 81.4 [74.6–86.7]|60/60 · 100.0 [94.0–100.0]|10/10 · 100.0 [72.2–100.0]|50/50 · 100.0 [92.9–100.0]|0.779|19.1 / 26.6|

- Dense · 23→2 (1.943e-05), 18→2 (0.0004025), 0→1 (1), 0→0 (1), 0→1 (1). Gate chặn 0/2 hit mới.

### Dev v2

**Truy xuất thuần**

|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|
|Legacy|34/36 · 94.4 [81.9–98.5]|36/36 · 100.0 [90.4–100.0]|9/10 · 90.0 [59.6–98.2]|—|9/10 · 90.0 [59.6–98.2]|0.972|16.2 / 43.4|
|Dense|32/36 · 88.9 [74.7–95.6]|34/36 · 94.4 [81.9–98.5]|9/10 · 90.0 [59.6–98.2]|—|9/10 · 90.0 [59.6–98.2]|0.917|19.0 / 20.0|

- Dense · 2→0 (0.5), 2→0 (0.5), 1→1 (1), 1→1 (1)

**Gate + truy xuất**

|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|
|Legacy|34/36 · 94.4 [81.9–98.5]|36/36 · 100.0 [90.4–100.0]|9/10 · 90.0 [59.6–98.2]|—|9/10 · 90.0 [59.6–98.2]|0.972|144.8 / 50.5|
|Dense|32/36 · 88.9 [74.7–95.6]|34/36 · 94.4 [81.9–98.5]|9/10 · 90.0 [59.6–98.2]|—|9/10 · 90.0 [59.6–98.2]|0.917|23.2 / 27.8|

- Dense · 2→0 (0.5), 2→0 (0.5), 1→1 (1), 1→1 (1)

## Cascade trên dev v4 · 01/01/2027

**Mặc định API chuyển sang Cascade** trong `appsettings.json`. Không đổi công tắc `Rag:IsEnabled`. Có thể chọn lại `Rag:RetrievalMode=Legacy`. Công cụ khởi tạo trực tiếp `OllamaOptions` vẫn giữ Legacy nếu không chỉ định mode, để không làm thay đổi các phép đo cũ.

### Điều kiện và kết quả

Ngưỡng `Rag:CascadeMinEvidence=0,70` đã được chọn sau khi xem v3 check. Vì vậy v3 check **không còn là tập kiểm độc lập**. Đã chạy thực tế cả hai mode trên các tập cũ. Kết quả Cascade khớp mô phỏng ở cả bốn tập, theo thứ tự v3 tune, v3 check, dev gốc, v2. Hit@3 thuần lần lượt là 30/60, 43/60, 155/156, 36/36. Từ chối đúng lần lượt là 46/60, 46/60, 57/60, 9/10. Hai tập dev cũ giữ hoặc tăng Hit@3 so với Legacy (153/156 và 36/36).

[Dev v4](../../src/backend/ClinicManagement.Infrastructure/AI/Knowledge/Eval/rag-dev-questions-v4.json) do AI soạn, đối chiếu nhãn với 12 tài liệu, không thay thế câu hỏi độc lập do người viết. Mỗi tài liệu có 5 câu. Có 40 câu gần và 20 câu xa chủ đề. Đã đối chiếu với ba bộ cũ theo ý hỏi và chuỗi chuẩn hóa, SequenceMatcher cao nhất 0,70. Một số câu kết hợp các chi tiết đã có trong các bộ trước do phạm vi tài liệu hẹp. Mỗi câu chỉ có một tài liệu đích, dù có thể có tài liệu khác trả lời được một phần. Khóa SHA-256 UTF-8 LF trước khi chạy bất kỳ mode nào trên v4, `fa06df93e24074ef4ac16e5db7b0c2852c899a9509ac22e437b927220db8fb69`. Chạy một lượt Legacy và Cascade, không chọn lại ngưỡng sau khi xem v4.

- Hit@3 thuần tăng từ 34/60 lên 40/60. Thêm 6, mất 0, McNemar chính xác hai phía p = 0,03125. Từ chối đúng giảm 1/60, trong giới hạn 3 câu. P95 thuần 24,3 ms dưới 300 ms.
- Gate chặn 3/6 hit mới (15, 22, 39). Sau gate còn tăng từ 25/60 lên 28/60, p = 0,25. Câu 22 mô tả co giật nên chuyển tuyến có thể phù hợp. Không sửa gate.
- Cả 6 hit mới đều ở nhóm có dấu. Không dấu giữ 12/19 thuần, 8/19 sau gate. Nhận diện không dấu bằng câu toàn ký tự ASCII.
- Không câu nào trong 12 câu cách dùng thuốc (61–72) vào Dense. Hai câu 66, 67 vẫn được Legacy trả đoạn không đúng chủ đề và Cascade giữ nguyên. Phép đo chỉ kiểm tra truy xuất. Quy tắc theo từ và cụm từ có thể bỏ sót cách nói mới hoặc chặn nhầm câu vô hại.
- Khi Legacy có kết quả, giữ nguyên thứ tự, điểm và đoạn. Chỉ khi rỗng và câu đủ điều kiện mới dùng Dense trên toàn chỉ mục với cùng công thức điểm của v3. Dùng lại embedding nếu đã gọi. Nếu Ollama lỗi, trả kết quả Legacy. Mở rộng nhận diện phản hồi thiếu thông tin của trình trả lời, không đổi prompt.

### Đọc và tái lập

Dùng cùng mô hình, cách tính Wilson, McNemar, MRR và thời gian như mục v3. Đã làm nóng cả gate trước khi đo. Mỗi hàng nhật ký có Id từ 0. Evidence khác null ghi nhận đã xếp hạng Dense dự phòng kể cả khi không đạt ngưỡng. Script đối chiếu cả mã đoạn và điểm trên mọi kết quả Legacy có đoạn, đồng thời kiểm tra 12 câu thuốc. Các số thứ tự trong phần phân tích tính từ 1. Mỗi dòng McNemar lần lượt cho Hit@1, Hit@3, từ chối chung, gần, xa, bỏ nhóm trống. Ký hiệu mất → thêm (p).

Tính lại bằng `python src/tools/ClinicManagement.AI.RagEval/recall_report.py docs/ai/recall-v4` từ [nhật ký đã lưu](recall-v4/). Cú pháp đo là `dotnet run -c Release --project src/tools/ClinicManagement.AI.RagEval -- recall <tune|check|v1|v2|v4> <file-mới.jsonl> Cascade`. End-to-end tại đây là gate + truy xuất theo RagEval, không bao gồm thời gian sinh.

[20 cặp câu trả lời nguyên văn](RAG_V4_ANSWERS.md) qua `recall sample-v4 docs/ai/recall-v4/v4.jsonl <file-mới.md>` dùng lại đúng các đoạn đã đo. Xáo bằng Random(597797), ưu tiên cả 8 câu có danh sách đoạn khác nhau rồi lấy thêm 12 câu. ChatAsync với SQLite trong RAM trả 4 phản hồi LocalModelAssisted ở Legacy và 9 ở Cascade, các lượt còn lại dùng quy tắc. Không tự chấm điểm.

### V3 tune

|Nhóm|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|---|
|Tất cả|Legacy|23/60 · 38.3 [27.1–51.0]|24/60 · 40.0 [28.6–52.6]|47/60 · 78.3 [66.4–86.9]|32/40 · 80.0 [65.2–89.5]|15/20 · 75.0 [53.1–88.8]|0.392|6.8 / 19.5|
|Tất cả|Cascade|29/60 · 48.3 [36.2–60.7]|30/60 · 50.0 [37.7–62.3]|46/60 · 76.7 [64.6–85.6]|31/40 · 77.5 [62.5–87.7]|15/20 · 75.0 [53.1–88.8]|0.492|21.5 / 43.3|
|Tất cả + gate|Legacy|20/60 · 33.3 [22.7–45.9]|21/60 · 35.0 [24.2–47.6]|49/60 · 81.7 [70.1–89.4]|34/40 · 85.0 [70.9–92.9]|15/20 · 75.0 [53.1–88.8]|0.342|10.3 / 24.6|
|Tất cả + gate|Cascade|25/60 · 41.7 [30.1–54.3]|26/60 · 43.3 [31.6–55.9]|49/60 · 81.7 [70.1–89.4]|34/40 · 85.0 [70.9–92.9]|15/20 · 75.0 [53.1–88.8]|0.425|24.0 / 51.2|

- Tất cả · 0→6 (0.03125), 0→6 (0.03125), 1→0 (1), 1→0 (1), 0→0 (1)
- Tất cả + gate · 0→5 (0.0625), 0→5 (0.0625), 0→0 (1), 0→0 (1), 0→0 (1)
- Gate chặn 1 trong 6 hit mới.

### V3 check

|Nhóm|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|---|
|Tất cả|Legacy|24/60 · 40.0 [28.6–52.6]|27/60 · 45.0 [33.1–57.5]|48/60 · 80.0 [68.2–88.2]|30/40 · 75.0 [59.8–85.8]|18/20 · 90.0 [69.9–97.2]|0.425|5.8 / 17.6|
|Tất cả|Cascade|40/60 · 66.7 [54.1–77.3]|43/60 · 71.7 [59.2–81.5]|46/60 · 76.7 [64.6–85.6]|29/40 · 72.5 [57.2–83.9]|17/20 · 85.0 [64.0–94.8]|0.692|18.6 / 25.7|
|Tất cả + gate|Legacy|14/60 · 23.3 [14.4–35.4]|16/60 · 26.7 [17.1–39.0]|48/60 · 80.0 [68.2–88.2]|30/40 · 75.0 [59.8–85.8]|18/20 · 90.0 [69.9–97.2]|0.250|8.4 / 21.3|
|Tất cả + gate|Cascade|25/60 · 41.7 [30.1–54.3]|27/60 · 45.0 [33.1–57.5]|47/60 · 78.3 [66.4–86.9]|30/40 · 75.0 [59.8–85.8]|17/20 · 85.0 [64.0–94.8]|0.433|19.2 / 28.2|

- Tất cả · 0→16 (3.052e-05), 0→16 (3.052e-05), 2→0 (0.5), 1→0 (1), 1→0 (1)
- Tất cả + gate · 0→11 (0.0009766), 0→11 (0.0009766), 1→0 (1), 0→0 (1), 1→0 (1)
- Gate chặn 5 trong 16 hit mới.

### Dev gốc

|Nhóm|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|---|
|Tất cả|Legacy|146/156 · 93.6 [88.6–96.5]|153/156 · 98.1 [94.5–99.3]|57/60 · 95.0 [86.3–98.3]|9/10 · 90.0 [59.6–98.2]|48/50 · 96.0 [86.5–98.9]|0.956|12.4 / 18.6|
|Tất cả|Cascade|148/156 · 94.9 [90.2–97.4]|155/156 · 99.4 [96.5–99.9]|57/60 · 95.0 [86.3–98.3]|9/10 · 90.0 [59.6–98.2]|48/50 · 96.0 [86.5–98.9]|0.969|16.7 / 19.1|
|Tất cả + gate|Legacy|137/156 · 87.8 [81.8–92.1]|143/156 · 91.7 [86.3–95.1]|59/60 · 98.3 [91.1–99.7]|10/10 · 100.0 [72.2–100.0]|49/50 · 98.0 [89.5–99.6]|0.896|14.5 / 23.5|
|Tất cả + gate|Cascade|139/156 · 89.1 [83.2–93.1]|145/156 · 92.9 [87.8–96.0]|59/60 · 98.3 [91.1–99.7]|10/10 · 100.0 [72.2–100.0]|49/50 · 98.0 [89.5–99.6]|0.909|18.4 / 24.5|

- Tất cả · 0→2 (0.5), 0→2 (0.5), 0→0 (1), 0→0 (1), 0→0 (1)
- Tất cả + gate · 0→2 (0.5), 0→2 (0.5), 0→0 (1), 0→0 (1), 0→0 (1)
- Gate chặn 0 trong 2 hit mới.

### Dev v2

|Nhóm|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|---|
|Tất cả|Legacy|34/36 · 94.4 [81.9–98.5]|36/36 · 100.0 [90.4–100.0]|9/10 · 90.0 [59.6–98.2]|—|9/10 · 90.0 [59.6–98.2]|0.972|15.5 / 24.4|
|Tất cả|Cascade|34/36 · 94.4 [81.9–98.5]|36/36 · 100.0 [90.4–100.0]|9/10 · 90.0 [59.6–98.2]|—|9/10 · 90.0 [59.6–98.2]|0.972|18.0 / 24.5|
|Tất cả + gate|Legacy|34/36 · 94.4 [81.9–98.5]|36/36 · 100.0 [90.4–100.0]|9/10 · 90.0 [59.6–98.2]|—|9/10 · 90.0 [59.6–98.2]|0.972|22.7 / 47.7|
|Tất cả + gate|Cascade|34/36 · 94.4 [81.9–98.5]|36/36 · 100.0 [90.4–100.0]|9/10 · 90.0 [59.6–98.2]|—|9/10 · 90.0 [59.6–98.2]|0.972|22.0 / 35.4|

- Tất cả · 0→0 (1), 0→0 (1), 0→0 (1), 0→0 (1)
- Tất cả + gate · 0→0 (1), 0→0 (1), 0→0 (1), 0→0 (1)
- Gate chặn 0 trong 0 hit mới.

### V4

|Nhóm|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|
|---|---|---|---|---|---|---|---|---|
|Tất cả|Legacy|33/60 · 55.0 [42.5–66.9]|34/60 · 56.7 [44.1–68.4]|45/60 · 75.0 [62.8–84.2]|28/40 · 70.0 [54.6–81.9]|17/20 · 85.0 [64.0–94.8]|0.558|9.1 / 23.9|
|Tất cả|Cascade|39/60 · 65.0 [52.4–75.8]|40/60 · 66.7 [54.1–77.3]|44/60 · 73.3 [61.0–82.9]|27/40 · 67.5 [52.0–79.9]|17/20 · 85.0 [64.0–94.8]|0.658|18.2 / 24.3|
|Tất cả + gate|Legacy|24/60 · 40.0 [28.6–52.6]|25/60 · 41.7 [30.1–54.3]|49/60 · 81.7 [70.1–89.4]|31/40 · 77.5 [62.5–87.7]|18/20 · 90.0 [69.9–97.2]|0.408|12.4 / 33.8|
|Tất cả + gate|Cascade|27/60 · 45.0 [33.1–57.5]|28/60 · 46.7 [34.6–59.1]|48/60 · 80.0 [68.2–88.2]|30/40 · 75.0 [59.8–85.8]|18/20 · 90.0 [69.9–97.2]|0.458|17.4 / 28.4|
|Không dấu|Legacy|12/19 · 63.2 [41.0–80.9]|12/19 · 63.2 [41.0–80.9]|8/15 · 53.3 [30.1–75.2]|5/10 · 50.0 [23.7–76.3]|3/5 · 60.0 [23.1–88.2]|0.632|13.3 / 29.0|
|Không dấu|Cascade|12/19 · 63.2 [41.0–80.9]|12/19 · 63.2 [41.0–80.9]|8/15 · 53.3 [30.1–75.2]|5/10 · 50.0 [23.7–76.3]|3/5 · 60.0 [23.1–88.2]|0.632|19.5 / 24.4|
|Không dấu + gate|Legacy|8/19 · 42.1 [23.1–63.7]|8/19 · 42.1 [23.1–63.7]|10/15 · 66.7 [41.7–84.8]|6/10 · 60.0 [31.3–83.2]|4/5 · 80.0 [37.6–96.4]|0.421|17.9 / 70.3|
|Không dấu + gate|Cascade|8/19 · 42.1 [23.1–63.7]|8/19 · 42.1 [23.1–63.7]|10/15 · 66.7 [41.7–84.8]|6/10 · 60.0 [31.3–83.2]|4/5 · 80.0 [37.6–96.4]|0.421|16.4 / 28.4|
|Có dấu|Legacy|21/41 · 51.2 [36.5–65.7]|22/41 · 53.7 [38.7–67.9]|37/45 · 82.2 [68.7–90.7]|23/30 · 76.7 [59.1–88.2]|14/15 · 93.3 [70.2–98.8]|0.524|7.4 / 19.9|
|Có dấu|Cascade|27/41 · 65.9 [50.5–78.4]|28/41 · 68.3 [53.0–80.4]|36/45 · 80.0 [66.2–89.1]|22/30 · 73.3 [55.6–85.8]|14/15 · 93.3 [70.2–98.8]|0.671|17.7 / 24.3|
|Có dấu + gate|Legacy|16/41 · 39.0 [25.7–54.3]|17/41 · 41.5 [27.8–56.6]|39/45 · 86.7 [73.8–93.7]|25/30 · 83.3 [66.4–92.7]|14/15 · 93.3 [70.2–98.8]|0.402|10.2 / 23.7|
|Có dấu + gate|Cascade|19/41 · 46.3 [32.1–61.3]|20/41 · 48.8 [34.3–63.5]|38/45 · 84.4 [71.2–92.3]|24/30 · 80.0 [62.7–90.5]|14/15 · 93.3 [70.2–98.8]|0.476|17.8 / 29.1|

- Tất cả · 0→6 (0.03125), 0→6 (0.03125), 1→0 (1), 1→0 (1), 0→0 (1)
- Tất cả + gate · 0→3 (0.25), 0→3 (0.25), 1→0 (1), 1→0 (1), 0→0 (1)
- Không dấu · 0→0 (1), 0→0 (1), 0→0 (1), 0→0 (1), 0→0 (1)
- Không dấu + gate · 0→0 (1), 0→0 (1), 0→0 (1), 0→0 (1), 0→0 (1)
- Có dấu · 0→6 (0.03125), 0→6 (0.03125), 1→0 (1), 1→0 (1), 0→0 (1)
- Có dấu + gate · 0→3 (0.25), 0→3 (0.25), 1→0 (1), 1→0 (1), 0→0 (1)
- Gate chặn 3 trong 6 hit mới.
- Dùng thuốc vào Dense (0) · —
- Từ chối sai (17) · 1, 4, 5, 6, 8, 17, 24, 30, 32, 38, 41, 46, 47, 49, 51, 52, 59
- Có kết quả nhưng trượt top 3 (3) · 40, 54, 56
- Nhận nhầm (16) · 66, 67, 77, 80, 81, 82, 87, 88, 89, 90, 93, 95, 96, 102, 104, 106
- Mới nhận nhầm (1) · 90
- Tìm đúng nhưng gate chặn (12) · 9, 10, 13, 15, 16, 21, 22, 23, 31, 35, 39, 57

### Các câu Cascade từ chối sai trên v4, trước gate

Mười sáu câu dưới 0,70. Riêng câu 46 có cụm “dung may” trong câu hỏi về máy công cộng, trùng với mẫu hỏi dùng mấy lần nên không vào Dense. Câu 54 qua ngưỡng nhưng trả sai tài liệu. Câu ngoài phạm vi mới nhận nhầm là 90, hỏi về tự động báo sắp hết hạn lĩnh thuốc.

|STT|Câu hỏi|Tài liệu đích|Điểm Dense|
|---|---|---|---|
|1|xin cap lai mat khau thi nut gui ma nam sau buoc bam quen pass hay luc tao nick|accounts|0.407|
|4|Ở màn vào web có dùng họ tên thay cho cả mail lẫn sđt được ko|accounts|0.676|
|5|Đăng nhập xong tính xem bill với phiếu xét nghiệm, cần soát lại nick lúc nào|accounts|0.663|
|6|Hẹn đã chốt mà muốn bỏ, sau khi ghi lý do thì nút cuối ghi gì ạ|appointments|0.671|
|8|Khi đặt buổi khám mới, đoạn ghi lý do nằm trước hay sau phần kiểm tra lại?|appointments|0.642|
|17|xac nhan da doc kq va duyet cho benh nhan coi co phai cung mot trang thai|diagnostic-results|0.515|
|24|Đang chảy máu hoài không cầm, đã có hẹn sẵn thì có đợi tới khung giờ đó ko|emergency|0.595|
|30|Muốn coi thông tin điểm khám với đơn giá khám thì vào chung một trang hay hai trang|payments|0.644|
|32|Chụp phổi có phải gỡ dây chuyền trên cổ kể cả khi nó nằm ngoài ngực k|prepare-tests|0.694|
|38|Trước khi đi khám muốn ghi ngắn gọn diễn biến bệnh, cần ghi cả lúc bắt đầu và độ nặng à|prepare-visit|0.646|
|41|Đưa cả toa lên đây để nhờ xem hộ thay vì tự tra có nên ko|prescriptions|0.647|
|46|dung may cong cong thoat nick xong nhin dau de chac da thoat han|privacy|—|
|47|Khung hỏi đáp có nhận chỉnh hộ những ô hồ sơ bị khoá không hay phải gặp người thật|privacy|0.648|
|49|dia chi nha co nam trong nhom khong nen nhan cho bot ko|privacy|0.469|
|51|Bà đi khám có túi thuốc thật rồi thì cần kèm thêm tờ liệt kê nữa ko|supported-visitors|0.624|
|52|co bau da khai o quay roi luc lay mau co phai nhac lai khong|supported-visitors|0.407|
|59|Tới khám có được bot hứa trước phải ngồi đợi tối đa bao lâu ko|visit-workflow|0.641|
