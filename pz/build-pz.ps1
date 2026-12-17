$ErrorActionPreference = 'Stop'

$template = 'C:\Users\kiril\AppData\Local\Temp\sample-pz.dotx'
$partsDir = 'C:\Users\kiril\AppData\Local\Temp\pz-parts'
$outPath = 'C:\Users\kiril\Desktop\ПЗ OS Boot Manager Мелюх К.С.docx'

$word = New-Object -ComObject Word.Application
$word.Visible = $false
$word.DisplayAlerts = 0

try {
    if (Test-Path $outPath) { Remove-Item $outPath -Force }

    $doc = $word.Documents.Add($template)
    $doc.Content.Delete()
    $word.Selection.HomeKey(6) | Out-Null

    # Отключаем автозамену, чтобы не портить код и кавычки в листингах.
    $word.Options.AutoFormatAsYouTypeReplaceQuotes = 0
    $word.Options.AutoFormatAsYouTypeApplyNumberedLists = 0
    $word.Options.AutoFormatAsYouTypeApplyBulletedLists = 0
    $word.Options.AutoFormatAsYouTypeFormatListItemBeginning = 0

    $sel = $word.Selection
    $global:pendingBreak = $false
    $global:tableRows = New-Object System.Collections.Generic.List[object]
    $global:tableCaption = ''
    $global:refCounter = 0

    function Apply-Body([double]$size = 14, [int]$align = 3, [double]$first = 35.5, [double]$after = 0, [string]$font = 'Times New Roman') {
        $sel.ParagraphFormat.Alignment = $align
        $sel.ParagraphFormat.LeftIndent = 0
        $sel.ParagraphFormat.RightIndent = 0
        $sel.ParagraphFormat.FirstLineIndent = $first
        $sel.ParagraphFormat.SpaceBefore = 0
        $sel.ParagraphFormat.SpaceAfter = $after
        $sel.ParagraphFormat.LineSpacingRule = 0
        $sel.Font.Name = $font
        $sel.Font.Size = $size
        $sel.Font.Bold = 0
        $sel.Font.Italic = 0
        $sel.Font.Color = 0
        $sel.Font.Spacing = 0
    }

    function Begin-Block([int]$style = -1) {
        $sel.Style = $style
        $sel.ParagraphFormat.PageBreakBefore = 0
        $sel.ParagraphFormat.KeepWithNext = 0
        if ($global:pendingBreak) {
            $sel.ParagraphFormat.PageBreakBefore = -1
        }
    }

    function End-Block([string]$text) {
        if ($text.Length -gt 0) { $sel.TypeText($text) }
        $sel.TypeParagraph()
        $sel.ParagraphFormat.PageBreakBefore = 0
        $sel.ParagraphFormat.KeepWithNext = 0
        $global:pendingBreak = $false
    }

    function Add-Heading([string]$text, [int]$styleId, [double]$size, [double]$after, [int]$align) {
        Begin-Block $styleId
        Apply-Body -size $size -align $align -first 0 -after $after
        $sel.Font.Bold = -1
        $sel.ParagraphFormat.KeepWithNext = -1
        End-Block $text
    }

    function Flush-Table {
        if ($global:tableRows.Count -eq 0) { return }

        $rows = $global:tableRows
        $cols = 0
        foreach ($row in $rows) { if ($row.Count -gt $cols) { $cols = $row.Count } }

        $table = $doc.Tables.Add($sel.Range, $rows.Count, $cols)
        $table.Style = -155
        $table.Borders.InsideLineStyle = 1
        $table.Borders.OutsideLineStyle = 1
        $table.Range.Font.Name = 'Times New Roman'
        $table.Range.Font.Size = 12
        $table.Range.Font.Bold = 0
        $table.Range.ParagraphFormat.FirstLineIndent = 0
        $table.Range.ParagraphFormat.SpaceBefore = 0
        $table.Range.ParagraphFormat.SpaceAfter = 0
        $table.Range.ParagraphFormat.LineSpacingRule = 0
        $table.Range.ParagraphFormat.Alignment = 0
        $table.Range.Cells.VerticalAlignment = 1

        for ($r = 1; $r -le $rows.Count; $r++) {
            for ($c = 1; $c -le $rows[$r - 1].Count; $c++) {
                $table.Cell($r, $c).Range.Text = $rows[$r - 1][$c - 1]
            }
        }

        $table.Rows.Item(1).HeadingFormat = -1
        $table.Rows.Item(1).Range.Font.Bold = -1
        $table.AutoFitBehavior(2)
        try { $table.Title = $global:tableCaption } catch { }
        try { $table.Rows.AllowBreakAcrossPages = $false } catch { }
        $global:tableCaption = ''

        $table.Range.Select()
        $sel.Collapse(0)
        $sel.TypeParagraph()
        $global:tableRows.Clear()
    }

    # Если таблица разорвана границей страницы, она делится на части:
    # перед продолжением добавляется подпись «Продолжение таблицы N»,
    # а строка заголовка повторяется в начале каждой части.
    function Split-TablesByPages {
        $null = $doc.ComputeStatistics(2)
        $doc.Repaginate()
        $made = $false
        for ($i = $doc.Tables.Count; $i -ge 1; $i--) {
            $t = $doc.Tables.Item($i)
            if ($t.Rows.Count -lt 4) { continue }

            $firstPage = [int]$t.Rows.Item(1).Range.Information(3)
            $splitRow = 0
            for ($r = 3; $r -le $t.Rows.Count; $r++) {
                if ([int]$t.Rows.Item($r).Range.Information(3) -ne $firstPage) { $splitRow = $r; break }
            }
            if ($splitRow -eq 0) { continue }

            $caption = ''
            try { $caption = [string]$t.Title } catch { }
            if (-not $caption) { $caption = 'Таблица' }

            $t.Rows.Item($splitRow).Range.Select()
            $sel.Collapse(1)
            $sel.SplitTable()
            $doc.Repaginate()

            $t2 = $doc.Tables.Item($i + 1)
            $start = [int]$t2.Range.Start
            $doc.Range($start - 1, $start - 1).Text = ($caption -replace '^Таблица', 'Продолжение таблицы')
            $doc.Repaginate()

            $t2 = $doc.Tables.Item($i + 1)
            $start = [int]$t2.Range.Start
            $capPara = $doc.Range($start - 2, $start - 1).Paragraphs.Item(1)
            $capPara.Alignment = 2
            $capPara.LeftIndent = 0
            $capPara.RightIndent = 0
            $capPara.FirstLineIndent = 0
            $capPara.SpaceBefore = 0
            $capPara.SpaceAfter = 6
            $capPara.LineSpacingRule = 0
            $capPara.Range.Font.Name = 'Times New Roman'
            $capPara.Range.Font.Size = 14
            $capPara.Range.Font.Bold = 0
            $capPara.Format.KeepWithNext = -1

            $src = $doc.Tables.Item($i)
            $cols = $t2.Columns.Count
            $t2.Rows.Add($t2.Rows.Item(1)) | Out-Null
            for ($c = 1; $c -le $cols; $c++) {
                $t2.Cell(1, $c).Range.Text = ([string]$src.Cell(1, $c).Range.Text).TrimEnd([char]13, [char]7)
            }
            $t2.Rows.Item(1).HeadingFormat = -1
            $t2.Rows.Item(1).Range.Font.Bold = -1
            try { $t2.Rows.AllowBreakAcrossPages = $false } catch { }
            try { $t2.Title = $caption } catch { }

            $global:continuationCount++
            $made = $true
        }
        return $made
    }

    # Если часть таблицы с подписью «Продолжение таблицы N» всё же оказалась
    # на той же странице, что и предыдущая часть, разрыв был лишним:
    # строки переносятся обратно, лишняя подпись удаляется.
    function Merge-SamePageContinuations {
        $null = $doc.ComputeStatistics(2)
        $doc.Repaginate()
        $made = $false
        for ($i = $doc.Tables.Count - 1; $i -ge 1; $i--) {
            $a = $doc.Tables.Item($i)
            $b = $doc.Tables.Item($i + 1)
            $titleA = ''
            $titleB = ''
            try { $titleA = [string]$a.Title } catch { }
            try { $titleB = [string]$b.Title } catch { }
            if (-not $titleA -or $titleA -ne $titleB) { continue }

            $aLastPage = [int]$a.Rows.Item($a.Rows.Count).Range.Information(3)
            $bFirstPage = [int]$b.Rows.Item(1).Range.Information(3)
            if ($bFirstPage -ne $aLastPage) { continue }

            $bStart = [int]$b.Range.Start
            $capPara = $doc.Range($bStart - 2, $bStart - 1).Paragraphs.Item(1)
            $capText = $capPara.Range.Text.Trim()
            if ($capText -notlike 'Продолжение таблицы*') { continue }

            $cols = $b.Columns.Count
            for ($r = 2; $r -le $b.Rows.Count; $r++) {
                [void]$a.Rows.Add()
                $newIndex = $a.Rows.Count
                for ($c = 1; $c -le $cols; $c++) {
                    $a.Cell($newIndex, $c).Range.Text = ([string]$b.Cell($r, $c).Range.Text).TrimEnd([char]13, [char]7)
                }
                $a.Rows.Item($newIndex).Range.Font.Bold = 0
            }

            # Позиции пересчитываются: добавленные строки сместили подпись.
            $bStart = [int]$b.Range.Start
            $capPara = $doc.Range($bStart - 2, $bStart - 1).Paragraphs.Item(1)
            $capStart = [int]$capPara.Range.Start
            $capEnd = [int]$capPara.Range.End
            if ($capEnd - 1 -gt $capStart) {
                $doc.Range($capStart, $capEnd - 1).Delete() | Out-Null
            }

            $b.Delete() | Out-Null
            try {
                $afterA = $doc.Range([int]$a.Range.End, [int]$a.Range.End + 1)
                $empty = $afterA.Paragraphs.Item(1)
                if ($empty.Range.Text.Trim().Length -eq 0 -and $empty.Range.Tables.Count -eq 0) {
                    $empty.Range.Delete() | Out-Null
                }
            } catch { }
            $global:continuationCount--
            $made = $true
            $i++
        }
        return $made
    }

    $partFiles = Get-ChildItem -Path $partsDir -Filter '*.txt' | Sort-Object Name

    foreach ($partFile in $partFiles) {
        $lines = [IO.File]::ReadAllLines($partFile.FullName, (New-Object System.Text.UTF8Encoding($true)))

        foreach ($line in $lines) {
            if ($line.Length -eq 0) { continue }

            $separator = $line.IndexOf('|')
            $token = if ($separator -ge 0) { $line.Substring(0, $separator) } else { $line }
            $value = if ($separator -ge 0) { $line.Substring($separator + 1) } else { '' }

            # Таблица завершается, как только встретился токен, отличный от строки.
            if ($token -ne 'TROW' -and $global:tableRows.Count -gt 0) {
                Flush-Table
            }

            switch ($token) {
                'TITLE' {
                    Begin-Block
                    Apply-Body -size 14 -align 1 -first 0 -after 100
                    $sel.ParagraphFormat.SpaceBefore = 120
                    $sel.Font.Bold = -1
                    End-Block $value
                }
                'TITLEBLOCK' {
                    Begin-Block
                    Apply-Body -size 14 -align 0 -first 0 -after 0
                    $sel.ParagraphFormat.LeftIndent = 233.9
                    End-Block $value
                }
                'TOC' {
                    Begin-Block
                    Apply-Body -size 16 -align 0 -first 0 -after 24
                    $sel.Font.Bold = -1
                    End-Block 'ОГЛАВЛЕНИЕ'

                    $tocRange = $sel.Range
                    $doc.Fields.Add($tocRange, 13, 'TOC \o "1-3" \h \z \u', $true) | Out-Null
                    $sel.EndKey(6) | Out-Null
                }
                'H1' { Add-Heading $value -2 16 24 1 }
                'H1R' { Add-Heading $value -2 16 24 2 }
                'H1BR' {
                    $parts = $value -split '\|', 2
                    Begin-Block -2
                    Apply-Body -size 16 -align 1 -first 0 -after 24
                    $sel.Font.Bold = -1
                    $sel.ParagraphFormat.KeepWithNext = -1
                    $sel.TypeText($parts[0])
                    $sel.TypeText([string][char]11)
                    $sel.TypeText($parts[1])
                    $sel.TypeParagraph()
                    $global:pendingBreak = $false
                }
                'H2' { Add-Heading $value -3 15 12 3 }
                'P' {
                    Begin-Block
                    Apply-Body -size 14 -align 3 -first 35.5 -after 0
                    End-Block $value
                }
                'PB' { $global:pendingBreak = $true }
                'TCAP' {
                    Flush-Table
                    $parts = $value -split '\|', 2
                    Begin-Block
                    Apply-Body -size 14 -align 2 -first 0 -after 0
                    $sel.TypeText($parts[0])
                    $sel.ParagraphFormat.KeepWithNext = -1
                    $sel.TypeParagraph()
                    $sel.ParagraphFormat.KeepWithNext = 0

                    Begin-Block
                    Apply-Body -size 14 -align 1 -first 0 -after 12
                    $sel.TypeText($parts[1])
                    $sel.ParagraphFormat.KeepWithNext = -1
                    $sel.TypeParagraph()
                    $sel.ParagraphFormat.KeepWithNext = 0
                    $global:pendingBreak = $false
                    $global:tableCaption = $parts[0]
                }
                'TROW' {
                    $cells = $value -split '~'
                    $global:tableRows.Add($cells)
                }
                'FIG' {
                    Flush-Table
                    $parts = $value -split '\|', 4
                    $imagePath = $parts[0]
                    $number = $parts[1]
                    $caption = $parts[2]
                    $figWidth = 440
                    if ($parts.Count -ge 4 -and $parts[3]) { $figWidth = [int]$parts[3] }

                    # Подпись размещается над рисунком: номер, затем название.
                    Begin-Block
                    Apply-Body -size 14 -align 2 -first 0 -after 0
                    $sel.TypeText($number)
                    $sel.ParagraphFormat.KeepWithNext = -1
                    $sel.TypeParagraph()
                    $sel.ParagraphFormat.KeepWithNext = 0
                    $global:pendingBreak = $false

                    Begin-Block
                    Apply-Body -size 14 -align 1 -first 0 -after 6
                    $sel.TypeText($caption)
                    $sel.ParagraphFormat.KeepWithNext = -1
                    $sel.TypeParagraph()
                    $sel.ParagraphFormat.KeepWithNext = 0
                    $global:pendingBreak = $false

                    Begin-Block
                    Apply-Body -size 14 -align 1 -first 0 -after 6
                    $shape = $doc.InlineShapes.AddPicture($imagePath, $false, $true, $sel.Range)
                    $shape.LockAspectRatio = -1
                    $shape.Width = $figWidth
                    $sel.EndKey(6) | Out-Null
                    $sel.TypeParagraph()
                    $global:pendingBreak = $false
                }
                'REF' {
                    $global:refCounter++
                    Begin-Block
                    Apply-Body -size 14 -align 3 -first 35.5 -after 0
                    End-Block ('{0}. {1}' -f $global:refCounter, $value)
                }
                'LCAP' {
                    Flush-Table
                    $parts = $value -split '\|', 2
                    Begin-Block
                    Apply-Body -size 14 -align 2 -first 0 -after 0
                    End-Block $parts[0]
                    Begin-Block
                    Apply-Body -size 14 -align 1 -first 0 -after 12
                    End-Block $parts[1]
                }
                'CODE' {
                    Begin-Block
                    Apply-Body -size 12 -align 0 -first 0 -after 0 -font 'Courier New'
                    End-Block $value
                }
                default { }
            }
        }

        Flush-Table
    }

    # Обновление полей: оглавление, номера страниц.
    $doc.Fields.Update() | Out-Null
    try { $doc.TablesOfContents.Item(1).Update() | Out-Null } catch { }

    # Разрыв таблиц границей страницы: подписи продолжений и повтор заголовков.
    $global:continuationCount = 0
    $guard = 0
    do {
        $didSplit = Split-TablesByPages
        $didMerge = Merge-SamePageContinuations
        $guard++
    } while (($didSplit -or $didMerge) -and $guard -lt 12)
    "continuation_captions=$($global:continuationCount) passes=$guard"

    $doc.Fields.Update() | Out-Null
    try { $doc.TablesOfContents.Item(1).Update() | Out-Null } catch { }

    $doc.SaveAs2($outPath, 16)
    "saved: $outPath"
    "pages=$($doc.ComputeStatistics(2)) words=$($doc.ComputeStatistics(0)) chars=$($doc.ComputeStatistics(3))"
    "tables=$($doc.Tables.Count) images=$($doc.InlineShapes.Count) fields=$($doc.Fields.Count)"
    $doc.Close($false)
}
finally {
    $word.Quit()
}
