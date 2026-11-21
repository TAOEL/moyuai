Attribute VB_Name = "Module1"
' C4-14 CDR 2024 坐标语义探测（2026-11-21，pip 虚拟桌面实机运行）
' 运行方式：工具>脚本>脚本编辑器(Alt+F11)>插入>模块>粘贴本文件内容>光标置于 Sub 内>运行
' 结论见 docs/m3/evidence/c4-probe-cdr-20261121.txt、c4-probe-cdr-center-20261121.txt、c4-probe-cdr-anchor-20261121.txt
' 只在新建临时文档操作；结果写证据文件；d.Close 不保存临时文档。
Sub ProbeC4()
    Dim d As Document
    Dim s As Shape
    Set d = CreateDocument
    d.Unit = cdrInch
    Set s = d.ActiveLayer.CreateRectangle2(1, 1, 2, 1)
    Dim msg As String
    msg = "host=CorelDRAW version=" & Application.VersionMajor & "." & Application.VersionMinor
    msg = msg & vbCrLf & "unit=cdrInch input=(1,1,2,1)"
    msg = msg & vbCrLf & "PositionX=" & s.PositionX & " PositionY=" & s.PositionY
    msg = msg & vbCrLf & "LeftX=" & s.LeftX & " TopY=" & s.TopY & " RightX=" & s.RightX & " BottomY=" & s.BottomY
    msg = msg & vbCrLf & "SizeWidth=" & s.SizeWidth & " SizeHeight=" & s.SizeHeight
    Dim f As Integer
    f = FreeFile
    Open "C:\Users\Administrator\Desktop\DEo\doubao\刀\docs\m3\evidence\c4-probe-cdr-20261121.txt" For Output As #f
    Print #f, msg
    Close #f
    d.Close
End Sub

Sub ProbeC4b()
    Dim d As Document
    Dim s As Shape
    Set d = CreateDocument
    d.Unit = cdrInch
    Set s = d.ActiveLayer.CreateRectangle2(1, 1, 2, 1)
    Dim msg As String
    msg = "CenterX=" & s.CenterX & " CenterY=" & s.CenterY
    msg = msg & vbCrLf & "PositionX=" & s.PositionX & " PositionY=" & s.PositionY
    msg = msg & vbCrLf & "LeftX=" & s.LeftX & " TopY=" & s.TopY & " RightX=" & s.RightX & " BottomY=" & s.BottomY
    Dim f As Integer
    f = FreeFile
    Open "C:\Users\Administrator\Desktop\DEo\doubao\刀\docs\m3\evidence\c4-probe-cdr-center-20261121.txt" For Output As #f
    Print #f, msg
    Close #f
    d.Close
End Sub

Sub ProbeC4c()
    Dim d As Document
    Dim s As Shape
    Set d = CreateDocument
    d.Unit = cdrInch
    Set s = d.ActiveLayer.CreateRectangle2(1, 1, 2, 1)
    Dim msg As String
    msg = "before: LeftX=" & s.LeftX & " CenterX=" & s.CenterX & " PositionX=" & s.PositionX & " TopY=" & s.TopY & " CenterY=" & s.CenterY & " PositionY=" & s.PositionY
    s.SizeWidth = 4
    msg = msg & vbCrLf & "afterW4: LeftX=" & s.LeftX & " CenterX=" & s.CenterX & " PositionX=" & s.PositionX & " TopY=" & s.TopY & " CenterY=" & s.CenterY & " PositionY=" & s.PositionY
    s.SizeHeight = 3
    msg = msg & vbCrLf & "afterH3: LeftX=" & s.LeftX & " CenterX=" & s.CenterX & " PositionX=" & s.PositionX & " TopY=" & s.TopY & " CenterY=" & s.CenterY & " PositionY=" & s.PositionY
    s.CenterX = 5
    msg = msg & vbCrLf & "afterCenterX5: LeftX=" & s.LeftX & " CenterX=" & s.CenterX & " PositionX=" & s.PositionX
    s.CenterY = 5
    msg = msg & vbCrLf & "afterCenterY5: TopY=" & s.TopY & " CenterY=" & s.CenterY & " PositionY=" & s.PositionY
    Dim f As Integer
    f = FreeFile
    Open "C:\Users\Administrator\Desktop\DEo\doubao\刀\docs\m3\evidence\c4-probe-cdr-anchor-20261121.txt" For Output As #f
    Print #f, msg
    Close #f
    d.Close
End Sub