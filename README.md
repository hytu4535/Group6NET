# Group6NET

Hệ thống quản lý thú cưng gồm ứng dụng web ASP.NET Core MVC và AI Service nhận diện chó/mèo. Web quản lý tài khoản, thú cưng, ảnh, dịch vụ và lịch sử nhận diện; AI Service phát hiện vật thể bằng YOLOX, tạo embedding bằng ONNX Runtime CPU và tìm hồ sơ gần nhất bằng FAISS-CPU.

## Thành phần

| Thành phần | Công nghệ / vai trò |
|---|---|
| `PetManagementSystem/` | ASP.NET Core MVC trên .NET 10, EF Core, SQL Server |
| `AI-Service/` | FastAPI, OpenCV, ONNX Runtime CPU, FAISS-CPU |
| `Storage/gallery/` | Ảnh hồ sơ thú cưng, được Web và AI Service sử dụng |
| `Storage/recognition/` | Ảnh được lưu khi người dùng xác nhận hồ sơ nhận diện |
| `AI-Service/vector_store/` | FAISS index và mapping giữa vector với thú cưng |
| `docker-compose.yml` | Chạy AI Service; Web và SQL Server chạy trên máy host |

Khi Web chạy trên cùng máy với Docker, nó gọi AI Service tại `http://127.0.0.1:8000`.

## Yêu cầu

- Git và Git LFS.
- .NET 10 SDK.
- SQL Server (Express, Developer hoặc LocalDB).
- Docker Desktop có Docker Compose; trên Windows nên bật WSL 2.
- Python 3.11 chỉ cần nếu muốn tự dựng lại FAISS index.

## 1. Clone nhánh và tải model

AI Service nằm trực tiếp trong repository, không phải submodule. Các model ONNX và FAISS index được quản lý bằng Git LFS. Cài Git LFS trước khi clone để lấy đầy đủ các tệp lớn:

```powershell
git lfs install
git clone --branch NThiY-Fix https://github.com/hytu4535/Group6NET.git
cd Group6NET
git lfs pull
```

Sau khi clone, cần có các tệp `AI-Service/models/pet-recognition-base.onnx`, `AI-Service/models/object_detection_yolox_2022nov.onnx`, `AI-Service/vector_store/pets.faiss` và `AI-Service/vector_store/mapping.json`. Ảnh mẫu trong `Storage/gallery/` cũng được lưu trong repository.

Nếu model hoặc index bị thiếu, kiểm tra Git LFS đã cài chưa rồi chạy lại `git lfs pull`. Không commit `.env`, thông tin đăng nhập hay dữ liệu nhận diện cá nhân lên Git.

## 2. Cấu hình khóa đồng bộ Web - AI

Web gửi khóa chia sẻ trong các yêu cầu thêm/xóa ảnh để AI Service xác thực. Mỗi thành viên tạo khóa riêng trên máy của mình; phải cấu hình cùng một giá trị cho Docker Compose và ASP.NET User Secrets.

Mở PowerShell tại thư mục gốc repository. Tạo `.env` mới:

```powershell
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$key = [Convert]::ToBase64String($bytes)
$rng.Dispose()

Set-Content -Path .env -Value "PET_AI_API_KEY=$key" -Encoding ascii
dotnet user-secrets set "AIService:ApiKey" $key --project PetManagementSystem
```

`.env` đã được Git bỏ qua. Nếu đã có `.env`, hãy chỉ thêm hoặc cập nhật dòng `PET_AI_API_KEY=...`; không ghi đè các thiết lập khác và không gửi giá trị khóa cho người khác.

## 3. Chạy AI Service

Từ thư mục gốc, build và khởi động container:

```powershell
docker compose up -d --build --force-recreate pet-ai-service
docker compose ps
curl.exe http://localhost:8000/health
```

Health response cần có `"status":"ok"` và `"ready":true`. Xem log nếu service chưa sẵn sàng:

```powershell
docker compose logs -f pet-ai-service
```

Docker Compose chỉ khởi chạy AI Service. Các model và gallery được mount chỉ đọc; `AI-Service/vector_store/` được mount có quyền ghi để lưu các cập nhật index. `Storage/recognition/` được mount để lưu ảnh nhận diện đã xác nhận.

## 4. Cấu hình SQL Server và database

Mở `PetManagementSystem/appsettings.json` và đặt `ConnectionStrings:DefaultConnection` trỏ tới SQL Server của bạn. Ví dụ SQL Server Express:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=localhost\\SQLEXPRESS;Database=PetsManager;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=30;"
}
```

Với LocalDB, dùng server `(localdb)\MSSQLLocalDB`. Không đưa connection string chứa mật khẩu vào Git.

Cài EF Core CLI nếu máy chưa có:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.12
```

Cập nhật database từ thư mục gốc repository:

```powershell
dotnet ef database update --project PetManagementSystem
```

Migration tạo/cập nhật cấu trúc database. Nếu database mới chưa có dữ liệu để đăng nhập hoặc thử nghiệp vụ, hãy nạp dữ liệu test theo quy trình của nhóm hoặc tạo dữ liệu qua ứng dụng.

`PetManagementSystem/Database/PetsManager.sql` là bản dump tham khảo. Không chạy trên database đang có dữ liệu nếu chưa kiểm tra nội dung; ưu tiên EF Core migrations cho cài đặt mới.

## 5. Chạy Web

Đảm bảo SQL Server đang chạy, database đã được cập nhật và AI Service đang healthy. Từ thư mục gốc:

```powershell
dotnet run --project PetManagementSystem
```

Hoặc mở `PetManagementSystem.slnx` trong Visual Studio và chạy project Web. URL phát triển:

- HTTP: `http://localhost:5269`
- HTTPS: `https://localhost:7172`

Nếu cần tin cậy chứng chỉ HTTPS phát triển:

```powershell
dotnet dev-certs https --trust
```

## 6. Kiểm tra nhanh

1. Mở `http://localhost:8000/health`; kết quả cần báo service sẵn sàng.
2. Mở Web tại `http://localhost:5269` và đăng nhập bằng tài khoản đã được thiết lập cho database.
3. Thêm thú cưng hoặc tải ảnh lên. Ảnh được lưu dưới `Storage/gallery/PET<ID>/`; các thao tác ảnh sẽ yêu cầu AI Service cập nhật index.
4. Mở chức năng nhận diện và cấp quyền webcam nếu muốn thử trực tiếp.

Nếu cập nhật ảnh không đồng bộ, kiểm tra khóa `PET_AI_API_KEY` trong `.env` có trùng với `AIService:ApiKey` trong User Secrets, sau đó xem log bằng `docker compose logs -f pet-ai-service`.

## Lưu ý về dữ liệu và nhận diện

- Không chạy `build_gallery.py` mỗi lần tải ảnh. Web đồng bộ ảnh và cập nhật FAISS theo từng ảnh; script này chỉ dùng khi cần dựng lại toàn bộ index.
- `Storage/gallery/` chứa ảnh mẫu được quản lý bằng Git. Ảnh và thay đổi dữ liệu do thành viên tạo khi test là dữ liệu cục bộ; không push dữ liệu test hoặc ảnh cá nhân nếu chưa được đồng ý.
- Các frame webcam không được lưu liên tục. Ảnh nhận diện chỉ được lưu khi người dùng xác nhận hồ sơ.
- YOLOX xác định vị trí chó/mèo, không xác định cá thể. Model embedding hiện tại chưa được xác thực cho nhận diện cá thể mèo; kết quả nhận diện mèo chỉ mang tính thử nghiệm.
- Model detector đi kèm `AI-Service/models/object_detection_yolox.LICENSE`; tham khảo giấy phép trước khi tái phân phối model ngoài phạm vi dự án.

## Lệnh Docker thường dùng

```powershell
docker compose up -d --build
docker compose ps
docker compose logs -f pet-ai-service
docker compose down
```

## Tự dựng lại FAISS index (tùy chọn)

Chỉ thực hiện khi cần tạo lại index từ gallery. Cài Python 3.11, sau đó từ thư mục gốc:

```powershell
cd AI-Service
python -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r requirements.txt
python scripts/build_gallery.py
```

Sau khi dựng lại index, quay về thư mục gốc và khởi động lại AI Service:

```powershell
cd ..
docker compose up -d --build --force-recreate pet-ai-service
```
