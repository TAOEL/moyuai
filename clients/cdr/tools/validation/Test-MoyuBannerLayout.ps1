param(
    [int]$PageNumber = 0,
    [switch]$Json
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

# Read-only diagnostic: dump shape coordinates on one page so banner
# background and text placement can be compared on the real host.
$app = $null
$document = $null
$pages = $null
$page = $null
$shapes = $null

try {
    $app = [Runtime.InteropServices.Marshal]::GetActiveObject("CorelDRAW.Application")
    $document = $app.ActiveDocument
    if ($null -eq $document) { throw "No active document." }

    $pages = $document.Pages
    if ($PageNumber -le 0) { $PageNumber = 1 }

    $page = $pages.Item($PageNumber)
    $shapes = $page.Shapes
    $items = @()
    for ($index = 1; $index -le $shapes.Count; $index++) {
        $shape = $null
        try {
            $shape = $shapes.Item($index)
            $text = ""
            try { $text = [string]$shape.Text.Story } catch { }
            $items += [pscustomobject]@{
                Index = $index
                Type = [string]$shape.Type
                Left = [double]$shape.LeftX
                Top = [double]$shape.TopY
                Right = [double]$shape.RightX
                Bottom = [double]$shape.BottomY
                CenterX = [double]$shape.CenterX
                CenterY = [double]$shape.CenterY
                Width = [double]$shape.SizeWidth
                Height = [double]$shape.SizeHeight
                Text = $text
            }
        }
        finally {
            if ($null -ne $shape -and [Runtime.InteropServices.Marshal]::IsComObject($shape)) {
                [Runtime.InteropServices.Marshal]::ReleaseComObject($shape) | Out-Null
            }
        }
    }

    $result = [pscustomobject]@{
        Document = [string]$document.Name
        Page = $PageNumber
        PageWidth = [double]$page.SizeWidth
        PageHeight = [double]$page.SizeHeight
        Shapes = $items
    }

    if ($Json) {
        $result | ConvertTo-Json -Depth 6
    }
    else {
        "DOC=$($result.Document) PAGE=$PageNumber SIZE=$($result.PageWidth)x$($result.PageHeight) SHAPES=$($items.Count)"
        $items | ForEach-Object {
            "S$($_.Index) type=$($_.Type) L=$($_.Left) T=$($_.Top) R=$($_.Right) B=$($_.Bottom) W=$($_.Width) H=$($_.Height) center=$($_.CenterX),$($_.CenterY) text='$($_.Text)'"
        }
    }
}
finally {
    foreach ($obj in @($shapes, $page, $pages, $document, $app)) {
        if ($null -ne $obj -and [Runtime.InteropServices.Marshal]::IsComObject($obj)) {
            [Runtime.InteropServices.Marshal]::ReleaseComObject($obj) | Out-Null
        }
    }
}
