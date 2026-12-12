# Copilot Instructions

## Project Guidelines
- Không tạo file preview .md khi lập kế hoạch hoặc thực hiện thay đổi; chỉ chỉnh sửa các file cần thiết trong workspace.
- Khi yêu cầu thay đổi có điểm chưa rõ, phải hỏi người dùng trước khi triển khai, không tự giả định; đặc biệt với logic nghiệp vụ và giao diện quản trị.
- Chức năng AI nhận diện thú cưng bằng hình ảnh chỉ thuộc phân hệ Admin/Staff, không phải chức năng mà khách hàng/end-user trực tiếp sử dụng.
- TC29 về nhận diện thú cưng bằng ảnh được xem là đạt khi AI Service Docker đang chạy và hệ thống hiển thị đúng danh sách ứng viên, độ tương đồng, ngưỡng khớp 0.75 và ngưỡng cần xác nhận 0.60.
- Khi trình bày danh sách chức năng, không tách các thuộc tính thành nhiều gạch đầu dòng lồng nhau; viết gộp trong một câu theo mẫu như “Thêm và chỉnh sửa thông tin: Mã thú cưng, Tên, Loài, ...”.

## Code Management
- Khi merge code, không lấy hoặc commit tài khoản/mật khẩu kết nối database; phải giữ connection string không chứa credentials và ưu tiên tích hợp có chọn lọc thay vì merge các thay đổi phá hủy ngoài phạm vi.

## User Management
- Trang Admin Customers không được nhập lại dữ liệu tài khoản đã quản lý ở Identity Users: khi chọn username có sẵn phải tự động lấy họ tên/email/SĐT/địa chỉ từ User, báo lỗi nếu username đã là customer và không cho thêm; form sửa không cho đổi username hoặc sửa các thông tin thuộc User.