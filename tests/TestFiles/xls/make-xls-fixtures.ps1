# Regenerates the .xls fixtures of Veil.Core.Tests with Excel (COM automation, hidden window).
# All data is FAKE. Usage: pwsh -File tests/TestFiles/xls/make-xls-fixtures.ps1
# One fixture only: pwsh -Command "& ./tests/TestFiles/xls/make-xls-fixtures.ps1 -Only autofilter,special"
# Needs desktop Excel. Files: basic.xls, lost-parts.xls, encrypted.xls, excel95.xls, empty.xls, autofilter.xls, special.xls.
param([string[]]$Only = @())   # fixtures to regenerate (default: all), e.g. -Only autofilter,special
$ErrorActionPreference = 'Stop'

$outputFolder = $PSScriptRoot
$tempFolder = Join-Path ([System.IO.Path]::GetTempPath()) ('veil-xls-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempFolder | Out-Null

# Excel constants
$xlExcel8 = 56            # Excel 97-2003 (BIFF8)
$xlExcel5 = 39            # Excel 5.0/95 (BIFF5)
$xlSheetHidden = 0
$xlSheetVeryHidden = 2
$xlCenter = -4108
$xlLeft = -4131
$xlTop = -4160
$xlValidateList = 3
$xlValidAlertStop = 1
$xlColumnClustered = 51
$xlMsoTextBox = 1         # msoTextOrientationHorizontal

# Value2 is set through InvokeMember: the PowerShell COM adapter caches the type of the first value it sets and then
# fails on a value of another type (a string cell followed by a number, for instance).
function Write-Value($cell, $value) {
    [void][System.__ComObject].InvokeMember('Value2', [System.Reflection.BindingFlags]::SetProperty, $null, $cell, @($value))
}

function Set-Cell($sheet, [int]$row, [int]$column, $value, [string]$numberFormat = '') {
    $cell = $sheet.Cells.Item($row, $column)
    if ($numberFormat -ne '') {
        $cell.NumberFormat = $numberFormat
    }
    Write-Value $cell $value
}

function Set-Row($sheet, [int]$row, [object[]]$values) {
    for ($i = 0; $i -lt $values.Count; $i++) {
        Write-Value $sheet.Cells.Item($row, $i + 1) $values[$i]
    }
}

function Write-TinyBmp([string]$path) {
    # 4x4 24-bit bitmap, red pixels: 54-byte header + 4 rows of 12 bytes.
    $bytes = New-Object byte[] 102
    $bytes[0] = 0x42; $bytes[1] = 0x4D
    [BitConverter]::GetBytes([int]102).CopyTo($bytes, 2)
    [BitConverter]::GetBytes([int]54).CopyTo($bytes, 10)
    [BitConverter]::GetBytes([int]40).CopyTo($bytes, 14)
    [BitConverter]::GetBytes([int]4).CopyTo($bytes, 18)
    [BitConverter]::GetBytes([int]4).CopyTo($bytes, 22)
    [BitConverter]::GetBytes([int16]1).CopyTo($bytes, 26)
    [BitConverter]::GetBytes([int16]24).CopyTo($bytes, 28)
    [BitConverter]::GetBytes([int]48).CopyTo($bytes, 34)
    for ($pixel = 0; $pixel -lt 16; $pixel++) {
        $bytes[54 + ($pixel * 3) + 2] = 0xFF
    }
    [System.IO.File]::WriteAllBytes($path, $bytes)
}

function Remove-IfExists([string]$path) {
    if (Test-Path -LiteralPath $path) {
        Remove-Item -LiteralPath $path -Force
    }
}

function New-Basic($excel, [string]$path) {
    $excel.SheetsInNewWorkbook = 4
    $book = $excel.Workbooks.Add()
    try {
        $customers = $book.Worksheets.Item(1)
        $orders = $book.Worksheets.Item(2)
        $hidden = $book.Worksheets.Item(3)
        $veryHidden = $book.Worksheets.Item(4)
        $customers.Name = 'Khách hàng'
        $orders.Name = 'Đơn hàng'
        $hidden.Name = 'Sheet ẩn'
        $veryHidden.Name = 'Sheet rất ẩn'

        # Sheet 1: header row + customers.
        Set-Row $customers 1 @('Họ tên', 'SĐT', 'Email', 'CCCD', 'Ngày', 'Cờ', 'Lỗi', 'Công thức chữ', 'Công thức số', 'Tiền', 'Cột ẩn')
        $customers.Range('B2:B6').NumberFormat = '@'
        $customers.Range('D2:D6').NumberFormat = '@'
        Set-Cell $customers 2 1 'Nguyễn Văn An'
        Set-Cell $customers 2 2 '0912 345 678'
        Set-Cell $customers 2 3 'an.nguyen@example.com'
        Set-Cell $customers 2 4 '001201012345'
        Set-Cell $customers 3 1 'Trần Thị Bình'
        $customers.Cells.Item(3, 2).NumberFormat = 'General'
        Write-Value $customers.Cells.Item(3, 2) ([double]912345678)      # phone stored as a number (leading 0 lost)
        Set-Cell $customers 3 3 'binh.tran@example.org'
        Set-Cell $customers 3 4 '079301098765'
        Set-Cell $customers 4 1 'Lê Hoàng Cường'
        Set-Cell $customers 4 2 '0987.654.321'
        Set-Cell $customers 4 3 'cuong.le@example.net'
        Set-Cell $customers 4 4 '034201055555'
        Set-Cell $customers 5 1 'Phạm Thu Dung'                    # this row is hidden below
        Set-Cell $customers 5 2 '0933 111 222'
        Set-Cell $customers 5 3 'dung.pham@example.com'
        Set-Cell $customers 5 4 '052301077777'

        # Typed cells in the first customer rows.
        Set-Cell $customers 2 5 ([double]45430) 'dd/mm/yyyy'         # a date
        Set-Cell $customers 2 6 $true
        Set-Cell $customers 3 6 $false
        $customers.Cells.Item(2, 7).Formula = '=NA()'
        $customers.Cells.Item(2, 8).Formula = '="lien he: "&"a.nguyen@example.com"'
        $customers.Cells.Item(2, 9).Formula = '=10*5+2'
        Set-Cell $customers 2 10 ([double]1234567.5) '#,##0.00 "đ"'
        Set-Cell $customers 3 10 ([double]89000) '#,##0.00 "đ"'
        Set-Cell $customers 2 11 '0944 555 666'

        # Merged range, alignment, widths, hidden row and column.
        Set-Cell $customers 7 1 'Ghi chú gộp ô (dữ liệu giả)'
        $customers.Range('A7:D7').Merge()
        Write-Value $customers.Range('A8') 'Căn giữa'
        $customers.Range('A8').HorizontalAlignment = $xlCenter
        Write-Value $customers.Range('B8') 'Xuống dòng, căn trên: dòng dài để thử'
        $customers.Range('B8').WrapText = $true
        $customers.Range('B8').VerticalAlignment = $xlTop
        Write-Value $customers.Range('C8') 'Thụt lề 2'
        $customers.Range('C8').HorizontalAlignment = $xlLeft
        $customers.Range('C8').IndentLevel = 2
        $customers.Rows.Item(8).RowHeight = 45
        $customers.Columns.Item(1).ColumnWidth = 24
        $customers.Columns.Item(2).ColumnWidth = 16
        $customers.Columns.Item(3).ColumnWidth = 30
        $customers.Columns.Item(11).Hidden = $true
        $customers.Rows.Item(5).Hidden = $true

        $customers.PageSetup.CenterHeader = 'Hotline 0912 345 678'
        $customers.PageSetup.LeftFooter = 'cskh@example.com'

        # Sheet 2.
        Set-Row $orders 1 @('Mã đơn', 'Khách hàng', 'SĐT liên hệ', 'Tổng tiền')
        Set-Cell $orders 2 1 'DH-0001'
        Set-Cell $orders 2 2 'Nguyễn Văn An'
        Set-Cell $orders 2 3 '0912 345 678' '@'
        Set-Cell $orders 2 4 ([double]250000) '#,##0'
        Set-Cell $orders 3 1 'DH-0002'
        Set-Cell $orders 3 2 'Trần Thị Bình'
        Set-Cell $orders 3 3 '0912345678' '@'
        Set-Cell $orders 3 4 ([double]125000) '#,##0'
        $orders.Columns.Item(2).ColumnWidth = 22

        # Hidden sheets still hold data.
        Set-Row $hidden 1 @('Họ tên', 'Email')
        Set-Row $hidden 2 @('Võ Minh Khôi', 'khoi.vo@example.com')
        Set-Row $veryHidden 1 @('Họ tên', 'SĐT')
        Set-Cell $veryHidden 2 1 'Đặng Ngọc Lan'
        Set-Cell $veryHidden 2 2 '0901 222 333' '@'

        $hidden.Visible = $xlSheetHidden
        $veryHidden.Visible = $xlSheetVeryHidden
        $orders.Activate()                                           # the second sheet is the active one

        Remove-IfExists $path
        $book.SaveAs($path, $xlExcel8)
    }
    finally {
        $book.Close($false)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($book)
    }
}

function New-LostParts($excel, [string]$path, [string]$bitmapPath) {
    $excel.SheetsInNewWorkbook = 1
    $book = $excel.Workbooks.Add()
    try {
        $sheet = $book.Worksheets.Item(1)
        $sheet.Name = 'Phần mất'
        Set-Row $sheet 1 @('Họ tên', 'SĐT', 'Email', 'Trạng thái', 'Số lượng')
        Set-Cell $sheet 2 1 'Hoàng Gia Huy'
        Set-Cell $sheet 2 2 '0911 222 333' '@'
        Set-Cell $sheet 3 1 'Bùi Thanh Mai'
        Set-Cell $sheet 3 2 '0922 333 444' '@'
        Set-Cell $sheet 4 1 'Đỗ Quốc Việt'
        Set-Cell $sheet 4 2 '0933 444 555' '@'
        Set-Cell $sheet 2 5 ([double]3)
        Set-Cell $sheet 3 5 ([double]5)
        Set-Cell $sheet 4 5 ([double]8)

        # Comment (note) with a phone.
        [void]$sheet.Range('B2').AddComment('SĐT cũ: 0988 777 666')

        # Picture.
        [void]$sheet.Shapes.AddPicture($bitmapPath, $false, $true, 420, 10, 32, 32)

        # Text box with an email.
        $box = $sheet.Shapes.AddTextbox($xlMsoTextBox, 420, 60, 160, 40)
        $box.TextFrame2.TextRange.Text = 'Liên hệ: hop.thu@example.com'

        # mailto hyperlink.
        [void]$sheet.Hyperlinks.Add($sheet.Range('C2'), 'mailto:lien.he@example.com', '', '', 'lien.he@example.com')

        # List data validation.
        $validation = $sheet.Range('D2:D4').Validation
        $validation.Delete()
        [void]$validation.Add($xlValidateList, $xlValidAlertStop, 1, 'Mới,Đang xử lý,Hoàn tất')

        # User-defined name.
        [void]$book.Names.Add('VungDuLieu', "='Phần mất'!`$A`$1:`$E`$4")

        # Embedded chart.
        $chartObject = $sheet.ChartObjects().Add(20, 120, 320, 180)
        $chartObject.Chart.ChartType = $xlColumnClustered
        $chartObject.Chart.SetSourceData($sheet.Range('E1:E4'))

        # Chart sheet.
        [void]$book.Charts.Add()

        Remove-IfExists $path
        $book.SaveAs($path, $xlExcel8)
    }
    finally {
        $book.Close($false)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($book)
    }
}

function New-Encrypted($excel, [string]$path) {
    $excel.SheetsInNewWorkbook = 1
    $book = $excel.Workbooks.Add()
    try {
        $sheet = $book.Worksheets.Item(1)
        Set-Row $sheet 1 @('Họ tên', 'Email')
        Set-Row $sheet 2 @('Mạc Thanh Tâm', 'tam.mac@example.com')
        Remove-IfExists $path
        # Password to open: veil-test.
        $book.SaveAs($path, $xlExcel8, 'veil-test')
    }
    finally {
        $book.Close($false)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($book)
    }
}

function New-Excel95($excel, [string]$path) {
    $excel.SheetsInNewWorkbook = 2
    $book = $excel.Workbooks.Add()
    try {
        $sheet = $book.Worksheets.Item(1)
        $sheet.Name = 'Khach hang'
        Set-Row $sheet 1 @('Ho ten', 'SDT', 'Email', 'Tong')
        Set-Cell $sheet 2 1 'Nguyen Van An'
        Set-Cell $sheet 2 2 '0912 345 678' '@'
        Set-Cell $sheet 2 3 'an.nguyen@example.com'
        Set-Cell $sheet 2 4 ([double]100)
        Set-Cell $sheet 3 1 'Tran Thi Binh'
        Set-Cell $sheet 3 2 '0987 654 321' '@'
        Set-Cell $sheet 3 3 'binh.tran@example.org'
        Set-Cell $sheet 3 4 ([double]200)
        $sheet.Range('D4').Formula = '=SUM(D2:D3)'
        [void]$sheet.Range('A2').AddComment('Lien he: 0912 345 678')
        [void]$book.Names.Add('VungDuLieu', "='Khach hang'!`$A`$1:`$D`$3")
        Remove-IfExists $path
        $book.SaveAs($path, $xlExcel5)
    }
    finally {
        $book.Close($false)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($book)
    }
}

function New-Empty($excel, [string]$path) {
    $excel.SheetsInNewWorkbook = 1
    $book = $excel.Workbooks.Add()
    try {
        Remove-IfExists $path
        $book.SaveAs($path, $xlExcel8)
    }
    finally {
        $book.Close($false)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($book)
    }
}

function New-AutoFilter($excel, [string]$path) {
    $excel.SheetsInNewWorkbook = 1
    $book = $excel.Workbooks.Add()
    try {
        $sheet = $book.Worksheets.Item(1)
        $sheet.Name = 'Lọc'
        Set-Row $sheet 1 @('Họ tên', 'SĐT', 'Email')
        Set-Cell $sheet 2 1 'Ngô Bảo Châu'
        Set-Cell $sheet 2 2 '0911 000 111' '@'
        Set-Cell $sheet 2 3 'chau.ngo@example.com'
        Set-Cell $sheet 3 1 'Lý Tuấn Kiệt'
        Set-Cell $sheet 3 2 '0922 000 222' '@'
        Set-Cell $sheet 3 3 'kiet.ly@example.com'
        # The drop-down arrows of an AutoFilter are stored as combo-box objects (OBJ records), not as user content.
        [void]$sheet.Range('A1:C3').AutoFilter()
        Remove-IfExists $path
        $book.SaveAs($path, $xlExcel8)
    }
    finally {
        $book.Close($false)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($book)
    }
}

function New-Special($excel, [string]$path) {
    $excel.SheetsInNewWorkbook = 1
    $book = $excel.Workbooks.Add()
    try {
        $sheet = $book.Worksheets.Item(1)
        $sheet.Name = 'Đặc biệt'
        Set-Row $sheet 1 @('Họ tên', 'Ghi chú', 'Giờ', 'Ngày giờ', 'Số lớn', 'Số nhỏ', 'Thời lượng', 'Phần trăm')
        Set-Cell $sheet 2 1 'Cao Minh Đức'
        # A control character (not valid in XML), a literal that looks like an escape, padded text and a line break.
        Write-Value $sheet.Cells.Item(2, 2) ('ctl:' + [char]1 + [char]31 + ':end')
        Write-Value $sheet.Cells.Item(3, 2) 'literal _x0041_ here'
        Write-Value $sheet.Cells.Item(4, 2) '  padded  '
        Write-Value $sheet.Cells.Item(5, 2) ('line one' + [char]10 + 'line two')
        Set-Cell $sheet 2 3 ([double]0.5) 'hh:mm'
        Set-Cell $sheet 2 4 ([double]45430.75) 'dd/mm/yyyy hh:mm'
        Set-Cell $sheet 2 5 ([double]1E+25)
        Set-Cell $sheet 2 6 ([double]-0.000123456789)
        Set-Cell $sheet 2 7 ([double]1.5) '[h]:mm:ss'
        Set-Cell $sheet 2 8 ([double]0.256) '0.0%'
        Remove-IfExists $path
        $book.SaveAs($path, $xlExcel8)
    }
    finally {
        $book.Close($false)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($book)
    }
}

function Test-Wanted([string]$name) {
    return ($Only.Count -eq 0) -or ($Only -contains $name)
}

$excel = $null
try {
    $excel = New-Object -ComObject Excel.Application
    $excel.Visible = $false
    $excel.DisplayAlerts = $false

    $bitmapPath = Join-Path $tempFolder 'pixel.bmp'
    Write-TinyBmp $bitmapPath

    if (Test-Wanted 'basic') { New-Basic $excel (Join-Path $outputFolder 'basic.xls') }
    if (Test-Wanted 'lost-parts') { New-LostParts $excel (Join-Path $outputFolder 'lost-parts.xls') $bitmapPath }
    if (Test-Wanted 'encrypted') { New-Encrypted $excel (Join-Path $outputFolder 'encrypted.xls') }
    if (Test-Wanted 'excel95') { New-Excel95 $excel (Join-Path $outputFolder 'excel95.xls') }
    if (Test-Wanted 'empty') { New-Empty $excel (Join-Path $outputFolder 'empty.xls') }
    if (Test-Wanted 'autofilter') { New-AutoFilter $excel (Join-Path $outputFolder 'autofilter.xls') }
    if (Test-Wanted 'special') { New-Special $excel (Join-Path $outputFolder 'special.xls') }
    Write-Host 'Fixtures written to' $outputFolder
}
finally {
    if ($null -ne $excel) {
        $excel.Quit()
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($excel)
    }

    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    if (Test-Path -LiteralPath $tempFolder) {
        Remove-Item -LiteralPath $tempFolder -Recurse -Force
    }
}
