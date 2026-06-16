# Báo Cáo Tiến Độ — The Drink VN

**Dự án:** BanCaPheNuocGiaiKhat (ASP.NET Core 8 MVC)  
**Ngày báo cáo:** 16/06/2026  
**Nhánh:** `feat/online-order-flow` (merge từ `feat/order-flow`)

---

## Tổng Quan Tính Năng Đã Làm

| # | Tính năng | Commit | Role |
|---|-----------|--------|------|
| 1 | Bán hàng tại quầy (POS) + tạo hóa đơn | `fa58067` | Staff |
| 2 | Quản lý hóa đơn (danh sách + chi tiết + in PDF) | `fa58067` + `7b2cc7b` | Staff |
| 3 | Giỏ hàng (thêm / sửa số lượng / xóa) | `98dcc29` | Customer |
| 4 | Đặt hàng online (nhập địa chỉ giao hàng + xác nhận) | `98dcc29` | Customer |
| 5 | Quản lý đơn hàng online (duyệt + cập nhật trạng thái) | `98dcc29` | Staff |
| 6 | Phân trang + lọc đơn hàng / hóa đơn | `7b2cc7b` | Staff |
| 7 | Tìm kiếm / lọc sản phẩm trong POS | `7b2cc7b` | Staff |
| 8 | Theo dõi đơn hàng phía khách (danh sách + chi tiết) | `85339ff` | Customer |
| 9 | Toggle show/hide password ở Auth pages | `85339ff` | All |

---

## Chi Tiết Từng Tính Năng

### 1. Bán Hàng Tại Quầy — POS

**Commit:** `fa58067`  
**Mô tả:** Giao diện bán hàng dành cho nhân viên tại quầy. Staff chọn sản phẩm theo danh mục, nhập số lượng vào panel giỏ bên phải, nhập số tiền khách đưa, tạo hóa đơn ngay.

**Luồng gọi:**
```
Staff → GET /BanHang
        └─ BanHangController.Index()
              └─ db.Products (status="active", include Category)
              └─ → View(BanHangViewModel) — POS layout 2 cột

Staff → POST /BanHang/TaoHoaDon  [form: items[ProductId+Quantity] + CashGiven]
        └─ BanHangController.TaoHoaDon(TaoHoaDonInput)
              ├─ Kiểm tra có ít nhất 1 sản phẩm qty > 0
              ├─ Load Products từ DB theo danh sách ProductId
              ├─ Kiểm tra tồn kho từng sản phẩm
              ├─ Tạo Order (type="instore", status="delivered", paymentStatus="paid")
              │     └─ snapshot: ProductName + UnitPrice vào OrderItem
              ├─ Tính TotalAmount, ChangeAmount = CashGiven - TotalAmount
              ├─ Tạo Invoice (InvoiceCode="HD-{orderId}", CashGiven, ChangeAmount)
              ├─ db.SaveChangesAsync()
              └─ → RedirectToAction("ThanhToan", {invoiceId})

Staff → GET /BanHang/ThanhToan?invoiceId=X
        └─ → View hóa đơn (in ngay hoặc xem lại)
```

**Thiết kế quan trọng:** `OrderItem` lưu snapshot `ProductName` + `UnitPrice` thay vì FK tới sản phẩm — hóa đơn không thay đổi dù sản phẩm bị sửa/xóa giá sau này.

---

### 2. Quản Lý Hóa Đơn

**Commit:** `fa58067` (CRUD) + `7b2cc7b` (phân trang + export PDF)  
**Mô tả:** Staff xem danh sách hóa đơn theo thứ tự mới nhất, xem chi tiết, in PDF, xóa hóa đơn.

**Luồng gọi:**
```
Staff → GET /HoaDon?page=N
        └─ HoaDonController.Index(page)
              └─ db.Invoices (include Order→Staff), OrderByDescending(PaidAt)
              └─ Phân trang 10 / trang
              └─ → View(DanhSachHoaDonViewModel)

Staff → GET /HoaDon/ChiTiet/{id}
        └─ HoaDonController.ChiTiet(id)
              └─ db.Invoices (include Order→OrderItems)
              └─ → View(HoaDonChiTietViewModel)
              └─ Nút "In PDF" → window.print() [CSS @media print ẩn navbar/buttons]

Staff → POST /HoaDon/Xoa/{id}  [AntiForgery]
        └─ Xóa Invoice + Order (cascade xóa OrderItems)
```

**Export PDF:** Dùng `window.print()` + `@media print` CSS — không cần thư viện server-side (iTextSharp, DinkToPdf, v.v.).

---

### 3. Giỏ Hàng

**Commit:** `98dcc29`  
**Mô tả:** Customer thêm sản phẩm vào giỏ từ trang chi tiết sản phẩm, xem giỏ, điều chỉnh số lượng, xóa sản phẩm. Giỏ hàng được lưu DB (không dùng Session).

**Luồng gọi:**
```
Customer → GET /SanPham/Detail/{slug}
           └─ Form "Thêm vào giỏ" → POST /GioHang/Them

Customer → POST /GioHang/Them  [ProductId + Quantity]
           └─ GioHangController.Them(ThemVaoGioHangInput)
                 ├─ Kiểm tra Product tồn tại và status="active"
                 ├─ Kiểm tra Quantity ≤ StockQty
                 ├─ Nếu đã có CartItem (userId+productId) → cộng dồn số lượng
                 │     └─ Kiểm tra tổng mới ≤ StockQty
                 ├─ Nếu chưa có → Insert CartItem mới
                 └─ → Redirect /GioHang (kèm TempData["Success"])

Customer → GET /GioHang
           └─ GioHangController.Index()
                 └─ db.CartItems (UserId=current, include Product)
                 └─ → View(GioHangViewModel)

Customer → POST /GioHang/CapNhat  [CartItemId + Quantity]
           └─ Kiểm tra CartItem thuộc đúng user
           └─ Kiểm tra Quantity ≤ StockQty rồi update

Customer → POST /GioHang/Xoa  [CartItemId]
           └─ Kiểm tra CartItem thuộc đúng user rồi xóa
```

**Bảo mật:** Mọi thao tác đều verify `CartItem.UserId == currentUserId` — customer không thể xóa giỏ người khác.

---

### 4. Đặt Hàng Online

**Commit:** `98dcc29`  
**Mô tả:** Customer xem lại giỏ hàng, điền thông tin giao hàng (tên, SĐT, địa chỉ, ghi chú), xác nhận đặt. Đơn tạo ra ở `status="pending"`, giỏ hàng bị xóa sau khi đặt thành công.

**Luồng gọi:**
```
Customer → GET /DatHang/ThongTin
           └─ DatHangController.ThongTin()
                 ├─ Load CartItems (UserId, include Product)
                 ├─ Nếu giỏ trống → Redirect GioHang kèm lỗi
                 ├─ Pre-fill form từ User.FullName / Phone / Address
                 └─ → View(DatHangViewModel) — hiển thị items + form thông tin

Customer → POST /DatHang/XacNhan  [RecipientName + Phone + Address + Notes]
           └─ DatHangController.XacNhan(DatHangViewModel)
                 ├─ Load lại CartItems từ DB (không tin dữ liệu form)
                 ├─ Kiểm tra ModelState (Required fields)
                 ├─ Kiểm tra tồn kho từng sản phẩm
                 ├─ Tạo Order (type="online", status="pending", paymentStatus="unpaid")
                 ├─ Tạo OrderItems (snapshot tên + giá tại thời điểm đặt)
                 ├─ Tính TotalAmount
                 ├─ Xóa toàn bộ CartItems của user (RemoveRange)
                 ├─ db.SaveChangesAsync()
                 └─ → Redirect /DatHang/ThanhCong?orderId=X

Customer → GET /DatHang/ThanhCong?orderId=X
           └─ DatHangController.ThanhCong(orderId)
                 ├─ Load Order (verify CustomerId == currentUser)
                 └─ → View tóm tắt đặt hàng thành công
```

**Bảo mật quan trọng:** `XacNhan` load lại cart từ DB thay vì dùng giá từ form — ngăn giả mạo giá sản phẩm.

---

### 5. Quản Lý Đơn Hàng Online — Staff

**Commit:** `98dcc29` (luồng cơ bản) + `7b2cc7b` (phân trang + filter)  
**Mô tả:** Staff xem danh sách đơn hàng online, lọc theo trạng thái, xem chi tiết, chuyển trạng thái đơn, xác nhận thanh toán.

**Vòng đời trạng thái:**
```
pending ──→ processing ──→ shipping ──→ delivered (paymentStatus: paid)
                 │
                 └──→ cancelled
```

**Luồng gọi:**
```
Staff → GET /DonHangOnline?status=pending&page=N
        └─ DonHangOnlineController.Index(status, page)
              └─ db.Orders (type="online", include Customer)
              └─ Lọc theo status nếu có tham số
              └─ Phân trang 10 / trang
              └─ → View(DonHangOnlineListViewModel)

Staff → GET /DonHangOnline/ChiTiet/{id}
        └─ DonHangOnlineController.ChiTiet(id)
              └─ db.Orders (include Customer, Staff, OrderItems)
              └─ → View(DonHangOnlineChiTietViewModel)
              └─ Form buttons: [Xử lý] [Đang vận chuyển] [Đã giao] [Hủy] [Xác nhận TT]

Staff → POST /DonHangOnline/CapNhatTrangThai  [OrderId + NewStatus]
        └─ DonHangOnlineController.CapNhatTrangThai(input)
              ├─ Validate: NewStatus ∈ {pending, processing, shipping, delivered, cancelled}
              ├─ NewStatus="paid" → đặc biệt: Status="delivered", PaymentStatus="paid"
              ├─ Khi chuyển sang "processing" lần đầu → gán StaffId = nhân viên hiện tại
              ├─ Cập nhật UpdatedAt
              └─ → Redirect ChiTiet kèm TempData["Success"]
```

---

### 6. Theo Dõi Đơn Hàng — Customer

**Commit:** `85339ff`  
**Mô tả:** Customer xem danh sách tất cả đơn hàng của mình (lọc theo trạng thái, phân trang) và xem chi tiết từng đơn với hiển thị trạng thái hiện tại, thông tin giao hàng, danh sách sản phẩm.

**Luồng gọi:**
```
Customer → Navbar → "Đơn hàng của tôi"
           └─ GET /DatHang/DonHangCuaToi?status=X&page=N
                 └─ DatHangController.DonHangCuaToi(status, page)
                       ├─ Filter: CustomerId=current, type="online"
                       ├─ Lọc theo status nếu có
                       ├─ Phân trang 10 / trang
                       └─ → View(DonHangCuaToiListViewModel)

Customer → Click "Xem chi tiết" trên 1 đơn
           └─ GET /DatHang/TheoDoi/{id}
                 └─ DatHangController.TheoDoi(id)
                       ├─ Load Order (include OrderItems)
                       ├─ Verify: Order.CustomerId == currentUserId
                       ├─ Nếu không tìm thấy hoặc sai user → NotFound()
                       └─ → View(DonHangCuaToiChiTietViewModel)
                             ├─ Hiển thị trạng thái hiện tại nổi bật
                             ├─ Thông tin người nhận + địa chỉ
                             └─ Bảng danh sách sản phẩm + tổng tiền
```

**Bảo mật:** `TheoDoi` kiểm tra `Order.CustomerId == userId` trước khi trả về — customer không thể đoán OrderId để xem đơn người khác.

---

### 7. Phân Trang Server-Side

**Commit:** `7b2cc7b`  
**Mô tả:** Tất cả danh sách dài dùng phân trang server-side (không load toàn bộ data về client).

| Controller | Action | Page size | Filter |
|------------|--------|:---------:|--------|
| `DonHangOnlineController` | `Index` | 10 | `?status=` |
| `HoaDonController` | `Index` | 10 | — |
| `DatHangController` | `DonHangCuaToi` | 10 | `?status=` |

Pattern nhất quán dùng ở cả 3 controller:
```csharp
int totalItems = await query.CountAsync();
int totalPages = (int)Math.Ceiling((double)totalItems / pageSize);
page = Math.Clamp(page, 1, Math.Max(1, totalPages));
var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
```

---

### 8. Tìm Kiếm & Lọc trong POS

**Commit:** `7b2cc7b`  
**Mô tả:** Giao diện POS (`/BanHang`) thêm filter theo danh mục (sidebar) và ô tìm kiếm theo tên sản phẩm — xử lý bằng JavaScript client-side (filter DOM nodes), không cần reload trang.

---

### 9. Toggle Show/Hide Password

**Commit:** `85339ff`  
**Mô tả:** Thêm nút toggle (icon Bootstrap `bi-eye` / `bi-eye-slash`) vào các input password. Click toggle đổi `type="password"` ↔ `type="text"`.

**Trang áp dụng:** `Login.cshtml`, `Register.cshtml`, `ChangePassword.cshtml`

---

## Schema Database — Thay Đổi

### Migration 1: `AddOrdersOrderItemsInvoices` (commit `fa58067`)

```
Bảng orders:
  order_id        INT IDENTITY PK
  customer_id     INT NULL → users(user_id)
  staff_id        INT NULL → users(user_id)
  order_type      NVARCHAR(20) DEFAULT 'instore'   -- 'instore' | 'online'
  total_amount    DECIMAL(18,2)
  cash_given      DECIMAL(18,2) NULL
  change_amount   DECIMAL(18,2) NULL
  status          NVARCHAR(30) DEFAULT 'pending'
  payment_status  NVARCHAR(20) DEFAULT 'unpaid'
  created_at / updated_at  DATETIME2

Bảng order_items:
  order_item_id  INT IDENTITY PK
  order_id       INT FK → orders (CASCADE DELETE)
  product_id     INT NULL FK → products (SET NULL khi SP bị xóa)
  product_name   NVARCHAR(200)    -- snapshot tên tại thời điểm đặt
  unit_price     DECIMAL(18,2)    -- snapshot giá tại thời điểm đặt
  quantity       INT
  subtotal       DECIMAL(18,2)

Bảng invoices:
  invoice_id    INT IDENTITY PK
  order_id      INT FK → orders (CASCADE DELETE)
  invoice_code  NVARCHAR(50)     -- "HD-{orderId}"
  total_amount  DECIMAL(18,2)
  cash_given    DECIMAL(18,2)
  change_amount DECIMAL(18,2)
  paid_at       DATETIME2
  created_at    DATETIME2
```

### Migration 2: `ExtendOrderAndAddCart` (commit `98dcc29`)

```
Thêm vào bảng orders (cho đơn online):
  recipient_name   NVARCHAR(100) NULL
  recipient_phone  NVARCHAR(15)  NULL
  delivery_address NVARCHAR(300) NULL
  notes            NVARCHAR(500) NULL

Bảng cart_items (mới):
  cart_item_id  INT IDENTITY PK
  user_id       INT FK → users (CASCADE DELETE)
  product_id    INT NULL FK → products (SET NULL khi SP bị xóa)
  quantity      INT DEFAULT 1
  created_at / updated_at  DATETIME2
```

---

## Cấu Trúc File Thêm Mới

```
Controllers/
  BanHangController.cs          # POS bán tại quầy (Staff)
  GioHangController.cs          # Giỏ hàng (Customer)
  DatHangController.cs          # Đặt hàng + theo dõi đơn (Customer)
  DonHangOnlineController.cs    # Quản lý đơn online (Staff)
  HoaDonController.cs           # Hóa đơn (Staff)

Models/Entities/
  Order.cs                      # Đơn hàng (instore + online)
  OrderItem.cs                  # Dòng sản phẩm trong đơn (snapshot)
  Invoice.cs                    # Hóa đơn bán tại quầy
  CartItem.cs                   # Giỏ hàng customer

Models/
  BanHangViewModels.cs
  GioHangViewModels.cs
  DatHangViewModels.cs
  DonHangOnlineViewModels.cs
  HoaDonViewModels.cs

Views/
  BanHang/Index.cshtml          # POS: category tree + product grid + cart panel
  BanHang/ThanhToan.cshtml      # Preview hóa đơn trước khi in
  GioHang/Index.cshtml          # Danh sách giỏ hàng
  DatHang/ThongTin.cshtml       # Form nhập địa chỉ giao hàng
  DatHang/ThanhCong.cshtml      # Trang xác nhận đặt hàng thành công
  DatHang/DonHangCuaToi.cshtml  # Danh sách đơn hàng của customer
  DatHang/TheoDoi.cshtml        # Chi tiết + trạng thái theo dõi đơn
  DonHangOnline/Index.cshtml    # Danh sách đơn online (staff)
  DonHangOnline/ChiTiet.cshtml  # Chi tiết đơn + cập nhật trạng thái
  HoaDon/Index.cshtml           # Danh sách hóa đơn
  HoaDon/ChiTiet.cshtml         # Chi tiết hóa đơn + nút in PDF
```

---

## Phân Quyền Theo Role

| Chức năng | Admin | Staff | Customer |
|-----------|:-----:|:-----:|:--------:|
| Bán hàng tại quầy (POS) | — | ✓ | — |
| Xem / xóa hóa đơn | — | ✓ | — |
| Quản lý đơn hàng online | — | ✓ | — |
| Cập nhật trạng thái đơn | — | ✓ | — |
| Xem giỏ hàng | — | — | ✓ |
| Đặt hàng online | — | — | ✓ |
| Theo dõi đơn hàng | — | — | ✓ |

---