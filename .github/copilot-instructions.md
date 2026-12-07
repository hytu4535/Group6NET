# Copilot Instructions

## Project Guidelines
- Không tạo file preview .md khi lập kế hoạch hoặc thực hiện thay đổi; chỉ chỉnh sửa các file cần thiết trong workspace.
- Khi yêu cầu thay đổi có điểm chưa rõ, phải hỏi người dùng trước khi triển khai, không tự giả định; đặc biệt với logic nghiệp vụ và giao diện quản trị.

## User Management
- Trang Admin Customers không được nhập lại dữ liệu tài khoản đã quản lý ở Identity Users: khi chọn username có sẵn phải tự động lấy họ tên/email/SĐT/địa chỉ từ User, báo lỗi nếu username đã là customer và không cho thêm; form sửa không cho đổi username hoặc sửa các thông tin thuộc User.