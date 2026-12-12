# Group6NET — Hệ thống quản lý và nhận diện thú cưng

Đồ án kết hợp ứng dụng quản lý thú cưng trên nền tảng ASP.NET Core MVC với dịch vụ nhận diện cá thể bằng vector embedding, ONNX Runtime và FAISS.

## Tổng quan và cấu trúc thư mục

| Thư mục / tệp | Vai trò |
|---|---|
| `PetManagementSystem/` | Ứng dụng Web ASP.NET Core MVC, EF Core, đăng nhập/phân quyền và các chức năng quản lý thú cưng, dịch vụ, lịch sử nhận diện. |
| `AI-Service/` | Dịch vụ FastAPI phát hiện chó/mèo trong từng khung webcam bằng YOLOX, trích xuất embedding bằng ONNX Runtime CPU và tìm ứng viên bằng FAISS-CPU. Dockerfile nằm trong thư mục này. |
| `docker-compose.yml` | Chạy riêng AI Service; mount model, FAISS index, mapping, gallery và ảnh nhận diện từ máy host. |
| `PetManagementSystem.slnx` | Solution .NET. |

ASP.NET Core và SQL Server chạy trên máy host; Docker Compose chỉ khởi chạy AI Service. ASP.NET gọi AI qua `http://127.0.0.1:8000` khi chạy trên cùng máy.

## Yêu cầu môi trường

- Git.
- **.NET 10 SDK**. Project hiện target `net10.0` và sử dụng EF Core 10; .NET 8 SDK không thể build project hiện tại. Cài SDK từ [dotnet.microsoft.com/download](https://dotnet.microsoft.com/download).
- SQL Server (SQL Server Express/Developer hoặc LocalDB) và công cụ quản trị như SSMS.
- Docker Desktop với backend WSL 2.
- Nếu cần tải model hoặc tự tạo FAISS index: Python 3.11 và kết nối Internet.

Clone repository kèm AI Service:

```powershell
git clone --recurse-submodules https://github.com/hytu4535/Group6NET.git
cd Group6NET
```

Nếu đã clone trước đó mà chưa lấy submodule:

```powershell
git submodule update --init --recursive
```

> Bản model ONNX, index FAISS, mapping và ảnh gallery là tài nguyên dữ liệu lớn, không nên đóng gói vào image. Sau khi clone, cần chuẩn bị các tệp bên dưới nếu chúng chưa có trong thư mục làm việc.

## Bước 1: Khởi chạy AI Service bằng Docker

Kiểm tra các tệp đầu vào:

```text
AI-Service/
├── models/
│   ├── pet-recognition-base.onnx
│   ├── object_detection_yolox_2022nov.onnx  # detector chó/mèo (OpenCV Zoo, Apache-2.0)
│   └── object_detection_yolox.LICENSE       # license của model detector
├── vector_store/
│   ├── pets.faiss
│   └── mapping.json
...
Storage/
├── gallery/
│   └── PET.../             # ảnh hồ sơ; ảnh tải từ web được lưu tại đây theo mã PET
└── recognition/            # ảnh tải lên và ảnh webcam được lưu khi xác nhận hồ sơ
```

Ảnh thú cưng mới được lưu vào `Storage/gallery/PET<ID>/` và phục vụ qua `/gallery/...`. Khi thêm ảnh, Web yêu cầu AI Service đọc ảnh, trích xuất embedding và cập nhật FAISS theo từng ảnh; ảnh đã đồng bộ sẽ không tạo vector trùng lặp. Cơ chế tương tự áp dụng khi xóa ảnh hoặc thú cưng. Không chạy `build_gallery.py` cho mỗi lần tải ảnh vì script này dựng lại toàn bộ gallery; chỉ dùng để khởi tạo hoặc chủ động rebuild khi cần.

API đồng bộ gallery dùng một **khóa chia sẻ**: chuỗi bí mật nội bộ mà Web gửi trong request để AI Service xác thực Web. Đây không phải khóa public/private, không cần tự nhập hay gửi cho người khác. Tạo khóa một lần từ thư mục gốc solution; `.env` bị Git bỏ qua và ASP.NET lưu khóa bằng User Secrets:

```powershell
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$key = [Convert]::ToBase64String($bytes)
$rng.Dispose()

Set-Content -Path .env -Value "PET_AI_API_KEY=$key" -Encoding ascii
dotnet user-secrets set "AIService:ApiKey" $key --project PetManagementSystem
```

Chỉ cần tạo khóa một lần. Nếu `.env` đã có các thiết lập khác, hãy thêm/cập nhật riêng dòng `PET_AI_API_KEY=...` thay vì ghi đè toàn bộ file. Sau đó chạy/recreate AI Service để Docker đọc `.env`, rồi khởi động lại Web để ASP.NET nạp User Secrets:

```powershell
docker compose up -d --build --force-recreate pet-ai-service
dotnet run --project PetManagementSystem
```

Index và mapping được lưu thành các snapshot trong `AI-Service/vector_store`; Compose mount thư mục này có quyền ghi để các thay đổi được giữ lại sau khi container khởi động lại. Lần khởi động đầu tiên tự chuyển index `IndexFlatIP` và mapping cũ sang định dạng có ID mà không trích xuất lại embedding.

Nếu thiếu model, có thể cài dependency runtime rồi chạy script tải/kiểm tra model:

```powershell
cd AI-Service
python -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r requirements.txt
python scripts/test_pet_recognition.py
```

Nếu chưa có FAISS index và mapping, chuẩn bị ảnh trong các thư mục con `gallery/<PetId>/`, sau đó chạy:

```powershell
python scripts/build_gallery.py
cd ..
```

Từ thư mục gốc solution, build và chạy AI Service:

```powershell
docker compose up -d --build
```

Kiểm tra trạng thái và endpoint health:

```powershell
docker compose ps
curl.exe http://localhost:8000/health
```

Health response cần có `"status":"ok"` và `"ready":true`. Nếu container không healthy, xem log bằng `docker compose logs -f pet-ai-service`; thường cần kiểm tra lại model, index và `mapping.json`.

## Bước 2: Cấu hình SQL Server và cập nhật database

`appsettings.json` và `appsettings.Development.json` được commit để chia sẻ các thiết lập chung; chúng không chứa connection string, tên máy chủ SQL, tài khoản hay mật khẩu. Mỗi thành viên cần lưu connection string của máy mình bằng .NET User Secrets trước khi chạy ứng dụng:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=YOUR_SQL_SERVER_NAME;Database=PetsManager;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;Connect Timeout=30;" --project PetManagementSystem
```

Thay `YOUR_SQL_SERVER_NAME` bằng đúng tên instance trên máy bạn. Với LocalDB, có thể dùng `Server=(localdb)\\MSSQLLocalDB;Database=PetsManager;Trusted_Connection=True;TrustServerCertificate=True;`. Nếu SQL Server của bạn yêu cầu tài khoản/mật khẩu, chỉ lưu connection string đó trong User Secrets hoặc biến môi trường; tuyệt đối không đưa thông tin đăng nhập vào các file cấu hình được commit.

Nếu checkout cũ của bạn đang có các file `PetManagementSystem/appsettings.json` hoặc `appsettings.Development.json` local bị Git bỏ qua, hãy lưu connection string hiện tại vào User Secrets rồi di chuyển/xóa các file local đó trước khi pull. Sau khi cập nhật, đặt connection string riêng như lệnh trên; các file cấu hình dùng chung trong repository sẽ không ghi đè cấu hình database của từng máy.

Từ thư mục gốc solution, cập nhật database theo EF Core migrations:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.12
dotnet ef database update --project PetManagementSystem
```

Nếu `dotnet-ef` đã cài, bỏ qua lệnh cài đặt. Solution có migration `InitialCreate`.

Lịch hẹn có dịch vụ tính phí ngoài Combo cần cọc 30%, làm tròn lên 1.000 đồng; lịch chờ cọc giữ chỗ tối đa 30 phút. Khách online thanh toán qua VNPay, nhân viên có thể ghi nhận cọc tiền mặt. Các khoản VNPay cần hoàn được nhân viên hoàn thủ công trên cổng VNPay trước khi xác nhận trong hệ thống; thao tác xác nhận cần quyền `appointments.refund-deposit`.

`PetManagementSystem/Database/PetsManager.sql` là bản dump SQL mẫu. **Không chạy mù quáng trên database đang có dữ liệu**: kiểm tra nội dung trước khi import vì script dump có các thao tác xóa/tạo lại database. Ưu tiên EF Core migrations cho cài đặt mới.

## Bước 3: Chạy ứng dụng Web ASP.NET Core

Đảm bảo AI Service đang healthy và SQL Server đang chạy. Từ thư mục gốc:

```powershell
dotnet run --project PetManagementSystem
```

Hoặc mở `PetManagementSystem.slnx` trong Visual Studio và nhấn **F5**. Project hiện cấu hình launch URLs:

- HTTPS: `https://localhost:7172`
- HTTP: `http://localhost:5269`

Nếu trình duyệt cảnh báo chứng chỉ HTTPS khi chạy lần đầu, tin cậy chứng chỉ phát triển bằng:

```powershell
dotnet dev-certs https --trust
```

Đặt `AIService:BaseUrl` trong file cấu hình local thành `http://127.0.0.1:8000` khi ASP.NET chạy trực tiếp trên host và Docker publish cổng `8000`.

## Lệnh Docker hữu ích

Chạy lại và build image:

```powershell
docker compose up -d --build
```

Theo dõi log:

```powershell
docker compose logs -f
```

Kiểm tra trạng thái:

```powershell
docker compose ps
```

Dừng và gỡ container/network:

```powershell
docker compose down
```

Các thư mục `AI-Service/models` và `Storage/gallery` được bind-mount vào container ở chế độ chỉ đọc. `AI-Service/vector_store` và `Storage/recognition` được mount có quyền ghi để lưu trạng thái FAISS và ảnh tải lên; khung hình webcam chỉ được lưu khi người dùng xác nhận hồ sơ, không lưu các frame trong quá trình phát hiện liên tục.

Khi dùng webcam, trang gửi tuần tự từng khung JPEG đến AI Service. Giao diện vẽ bounding box và detection confidence, đồng thời hiển thị nhóm hồ sơ ứng viên tương ứng cho từng phát hiện; không chụp theo lô hoặc lưu các frame webcam. Detector chỉ tìm vị trí chó/mèo, không xác định cá thể; model embedding hiện tại chưa được xác thực cho nhận diện cá thể mèo, nên kết quả mèo chỉ mang tính thử nghiệm.
