# LibreOffice sync, 2026-12-22

What was looked at after the port was calibrated, what was brought over, and what waits. The next sync
starts from the commit named here.

- **Checked up to** `31445f4fa9` on LibreOffice master (2026-12-21), from the import base `d9d87d79c`
  (2026-07-30): 4,042 commits, of which about 2,180 touch code this port has a counterpart for.
- **Judge:** LibreOffice 26.8.4.1, the released build. The tests and scripts default to
  `/opt/libreoffice26.8`. The old daily, 26.8.3.0.0 `9dcd8a837588`, can no longer be downloaded; 26.8.3.1 is the
  first release that contains all of it.
- **Rule:** a change that is in 26.8.4.1 is ported. A change that is only in 27.2 or master is ported when it
  leaves every committed fixture where 26.8 puts it; otherwise it waits until the judge moves to 27.2.
- **Effect:** the sample-files corpus (947 documents) rendered before and after, compared page by page with
  26.8.4.1. The last column is the mean share of differing pixels over the changed files.

  | Track | Files | Changed | Closer | Further | Before | After |
  |---|---|---|---|---|---|---|
  | words | 338 | 14 | 11 | 1 | 3.43% | 2.55% |
  | slides | 302 | 118 | 105 | 5 | 2.10% | 1.77% |
  | sheets | 307 | 3 | 2 | 1 | 2.93% | 2.73% |

  The one Word file further away is `UG.CAO.00006`: 26.8.4.1 starts the body of pages 3 to 5 17 pt lower than the port
  does, which was so before the sync. Against 26.8.3.1 the decks look worse, because 26.8.4.1 itself moved.

## Brought over

| Local | Upstream | What changes |
|---|---|---|
| 6cb5de76c | 573985f6972 | A notched marker shortens the line's shaft by the whole marker again |
| f6aec500b | 3682493b88d | Fitted slide text keeps its ascent under reduced line spacing; bullets sized as drawn |
| fc4dd73fa | ea13a92b008 | A hyperlink that does not fit moves whole to the next line |
| c22f74e6b | 4ecf0f540b0, 19503a38d85 | EMF+ strings that end early are read as far as they go |
| e98618506 | 15ae209d28b | Pixels a run-length DIB skips are painted in palette entry 0 |
| 233c148c5 | fe2b90ec4bb | The missing-glyph box is drawn instead of a gap |
| d415b35c2 | f5ab315c4de | PowerPoint threaded comments are extracted |
| 3d8520afb, df1aa7688 | 49bd7e314bd, cda42b8ab22 | SmartArt found through `a:relIds` (PPTX, DOCX) |
| 8d486e9ab | 5044a9a5719 | Text of a `pie` shape sits in its ellipse. Differs from 26.8.4.1 |
| 6fde11663 | 6e445abec29 | Table-style corner cells need both flags. Differs from 26.8.4.1 |
| 2acba413f | 0bbac8713c4 | A group's shadow is cast by its shapes. Differs from 26.8.4.1 |
| 0305c3769 | 50603fa4088, 94ee093de7a, c59b85647d2 | Diagonal table cell borders. ODP as upstream; the PPTX half goes beyond it |
| 4d64aa7f9 | f3c00ada692 | Alternative text of a DOCX VML picture is extracted |
| 87d88b4e6 | 3aa0160c310 | Histograms are capped at 10,000 bins. Differs from 26.8.4.1 above that |
| ee5ce1293 | 9d756584c00 (half) | A fraction format on an integral part over 4294967295 reads `#FMT` |
| 196e09bc6 | 798e7fda307 | Polynomial trendlines take degrees 0 to 100 |
| b872e92af | 274fade1725, b71a8f85dd1 | An unpaired surrogate in a BIFF string reads as `?` |
| c7c0a8914 | 4e02a432caf | An icon index past the set's end means no icon, and the number stays |
| b9519a30c, 9e3ea0c05 | e92d181289f, 4dfa7ed89a9 | A line-aligned drawing hangs from its anchor line's top edge |
| b6aa305e3 | 39cecbad741 | A negative `w:before` or `w:after` is ignored |
| 8c6913688 | 18d836b3ed1, f6664a3fc80 (half) | `w:ilvl` 9 means not numbered |
| 6466cd6ee | 23b745e20d2 | A comment referenced inside a formula is extracted |
| 819d6146d | 965bf358cc3 | Margins that leave no body are shrunk. Differs from 26.8.4.1 on such pages |

Gaps in the port found on the way, with no new upstream commit behind them: 5880a98c8 (ODF list bullets),
16c8df7b5 (even-odd fill of custom geometry), 17f876026 (EMF polygon count guard), 1f848a00c (fraction formats),
621f241c3, cb5869007, 773da0464, bdc115f01 and 40e52dad9 (page and column breaks), 6344df019 (`w:col` widths), 00044ad2a (formula text
in extraction).

## Left out by the project's own note

`9688844b510` and `4c80cf93e03` (tdf#171555, non-breaking hyphen drawn as "-"). The note's reason was that 26.8.2
does not have it; 26.8.4.1 does, so the decision is worth taking again.

## Waiting for a 27.2 judge, or deferred

**Writer** (27)

- `f0e78f28ee6` repeated headings left off a page whose first row needs the room. Ported in 675059334 and reverted in
  e5df0e3f7: 26.8.4.1 keeps the headings, and two sample manuals moved away from it
- `f35003f9432` sw: let contextual spacing reach across a cell boundary
- `47104c82737` tdf#138027 writerfilter: shapes count as run content
- `5b36e890ec3` tdf#173649 sw: don't wrap docx text into a narrow gap beside a shape
- `388360bb073` cool#16218 writerfilter: apply the table alignment a table style sets
- `10d4f2a1732` cool#15691 sw: wrap header text around a floating object
- `756af9723bf` tdf#168474 tdf#168473 DOCX import: prefer field result run properties
- `2f194066ca1` Related: tdf#171708 sw: keep a no-wrap footer object clear of the text
- `2fd68a33652` tdf#163178 DOCX import: ignore column breaks in tables
- `51e04804629` Related tdf#51665 sw: paint diagonal table cell borders (step 3)
- `3ed6a6aa6bb` Related tdf#51665 sw: support diagonal table borders in ODF (step 2)
- `d074a941cc9` Related tdf#51665 sw: add attributes for diagonal table borders (step 1)
- `5785f998a27` tdf#168607 doc import: import PROP_TAB_STOP_DISTANCE 0
- `8a448e6243d` tdf#172113 sw ms import: remove early return
- `a9b60f8ba59` crashtesting: segv on loading rtf export of tdf136042-1.odt
- `0b151e25c8e` Related: tdf#171708 sw: keep floattable clear of a header/footer object
- `e668dc84eb9` tdf#173389 cui offapi sw xmloff: add custom compound-based hyphenation
- `f9f694f5d9f` tdf#173389 sw: add compound-based “smart” hyphenation for readability
- `69501748064` tdf#174315 cui offapi sw xmloff: split compound words across page
- `f17cd967a6e` tdf#174840 sw: fix justification of hyphenated compound words
- `af28a0a96f7` tdf#174839 sw: fix exceeding hyphens at minimum letter spacing
- `33e3d5bec5c` tdf#174841 sw: PDF export: fix lost hyphens at line shrinking
- `44c2205770b` rtf import: insert the INCLUDEPICTURE picture as a linked graphic
- `b257296ae05` sw: keep linked pictures in DOC import as links without checking the target
- `28e909122b3` Use gfx::Length in writerfilter to reduce hmm<->twip conversions
- `4e81073ad26` sw: use gfx::Length for position storage in SwFormatVertOrient/HoriOrient
- `1888a96efbb` tdf#168607 writerfilter: import PROP_TAB_STOP_DISTANCE as uInt16

**Calc and charts** (32)

- `94a1e0c05cb` tdf#165742 Step 5.17: Improve data label round-trip
- `b6a58342774` tdf#165742 Step 5.14: Assorted axis unit fixes
- `c26599741c2` tdf#165742 Step 5.12: Improve axis handling
- `0c8160d7e86` tdf#165742 Step 5.13: Support ownerIdx attribute
- `0bbeeeaf543` chart2: odf import/export of correlation circle chart
- `84129dd550c` chart2: draw the correlation circle plot
- `b0b4bad01f2` chart2: add a correlation circle chart type
- `048569ac7b1` xmloff: save the reflection effect to ODF
- `64fe896867c` tdf#166401: keep a placeholder's prompt in ODF
- `be205bb2149` cool#16078: ODF round-trip of the clip polygon
- `915756d80ab` cool#16289: draw glow, soft edge and reflection of legacy shapes
- `88fb015ede2` primitive2d: fix double glow and soft edge effect regression in shapes
- `d0afd66d497` chart: provide support for applying a glow effect to a chart element
- `1a33d1424c3` xmloff: round opacity given as a number on import
- `2942fb080fc` Revert "n758575: Use default printer settings only when explicity..."
- `9cdf7a7187a` sc: apply paper size only when page setup is valid
- `c67d0107aa4` sc: keep page setup of XLSX files from old Calc
- `f2531aab9b2` tdf#145726: Calc: print empty rows that carry a border
- `3487e467f03` tdf#160921 tdf#163088 sc GetNeededSize: setSubpixelPositioning
- `fb2661e94cb` xlsx import: apply neighbouring col formats as one range
- `2bcb07ac75c` keep a conditional format that runs to the last column in the default column data
- `56ff1ec6d30` ods import: treat column 1023 of a 1024 col table as the sheet edge
- `563e5cd461e` sc: don't allocate columns that a style or pattern leaves unchanged
- `8bca7a7c3f6` tdf#163115: Don't export hidden sheets to PDF
- `5826712e95a` sc: draw all pivot table frames with one thin line width
- `0753600cc28` sc: draw all pivot table output formatting in one class
- `2795944b411` sc: stop writing pivot table cell styles to the document
- `766e4da2bbc` tdf#122473 - Import alignment and axis-based pivot area formats
- `160014f44bc` Initial implementation of rendering for funnel charts
- `6d1c73240b7` Basic fix for funnel chart rendering
- `22b73ccfdc7` chart2: keep histogram axis labels in sync with bin settings
- `bf588c5d9a8` tdf#162830 sc LayoutStrings: use decimal size to fit repeat into width

**Impress and SmartArt** (41)

- `370e262391c` Related: tdf#163590 apply the autofit scales stored in pptx
- `52277daba81` cool#16279 sd: inherited autofit in PPTX lost on import
- `763cf92d195` oox: keep the no-wrap a slide placeholder takes from its layout
- `e48b4c37090` cool#16288 oox: Colored underline in PPTX is imported black
- `414943dda6d` oox: uFill should override inherited uFillTx on import
- `455aca291b7` tdf#165742 Step 5.21: Fix pareto import
- `ba35d06fae0` SmartArt: Diagram layout measured against the drawings
- `24eb90234e9` SmartArt: Diagram layout measured against the drawings II
- `4be48edc807` SmartArt: Diagram layout measured against the drawings III
- `b39647bd45e` SmartArt: Diagram layout measured against the drawings IV
- `52006a9d90b` SmartArt: Diagram fonts, turns and connectors after 15460
- `874b8ee52d4` SmartArt: Diagram text margins from the height and in points
- `ad4ef634231` SmartArt: Diagram rings, anchors, colors and fonts
- `f22a98ed68f` SmartArt: Diagram layout measured against the drawings V
- `0fc89a04f89` SmartArt: Diagram layout the same on import and re-layout
- `07ae7b3308f` SmartArt: turned Diagram shape at any angle
- `21c3d55e418` SmartArt: custom shape geometry without an SdrObject
- `114773a6c35` SmartArt New: Correct defaults for Constraint ...
- `837c05e6534` cool#16121 SmartArt correct vertical orientation
- `e1849f34400` SmartArt: Let a node fit its text into the available space
- `4358cb50426` SmartArt: Adapt ShapeModelID for BackgroundShape
- `d2858854331` SmartArt: all paragraphs and nodes of a shared Diagram shape
- `acb9ffb90c7` SmartArt: Find the shape showing a node's text over presOf
- `73855fa7296` Related tdf#33538: step 0 read encrypted info from the header
- `47afde11747` Related tdf#33538: step 1 read CryptSession10Container
- `48475c5c242` Related tdf#33538: step 2 parse PPT CryptSession10Container
- `d367ef9cc7f` Related tdf#33538: step 3 implement PPT RC4 CryptoAPI password verification
- `57828226ad2` Related tdf#33538: step 4 Implement password verification
- `dafa0700c7d` Related tdf#33538: fix step 4 Implement password verification
- `dd08a56e579` Related tdf#33538: step pre-5 add generic RC4 data decryption to PptCrypt
- `43122915b46` Related tdf#33538: step 5 Implement decryption of encrypted persist objects
- `51c4ae49e92` Related tdf#33538: step 6 Implement decryption of Pictures stream
- `52423fad8a9` Related tdf#33538/tdf#38370: deal with Powerpoint 2002 special case
- `db43b75a77d` tdf#165742 Step 5.20: Handle axis 'hidden' attribute
- `6c931d5c989` tdf#165742 Step 5.18: Fix data label visibility defaults
- `823ebe87ee8` oox: drop chartex series axis ids that name no usable axis
- `b80b1773410` cool#16183 oox: spread a SmartArt color list over its shapes
- `28341a69276` Adds color interpolation in the HSL color model
- `35cbebb0da0` oox: import the reflection effect of a shape
- `2c7f60bb0d4` svx: draw a reflection below a shape from its items
- `912545bb695` svx: add ReflectionEffect shape properties

**Text, vector and drawing layers** (6)

- `51147c2f8b9` tdf#174311: Don't split runs at formatting characters
- `63752383e47` Make the glow halo a grown and blurred outline
- `03ae072a731` drawinglayer: add ReflectionPrimitive2D impl. reflection effect
- `3b01193364d` tdf#157562, tdf#165965: Use the same layout to measure and draw partial text
- `75c371f3be7` tdf#174298: Fix missing mark after a zero width space with font fallback
- `fa9b4892258` clear image reader bitmaps before decoding into them

## Open, found on the way

- When LibreOffice re-applies a style it cloned for a `TOC \t` or `STYLEREF` field, it also discards the paragraph's own
  spacing, indents and alignment. That loses formatting and is not copied.
- When a table follows a page break, 26.8.4.1 drops the space above the first paragraph of its first cell. The port keeps it.
- A table never moves out of the way of a text frame (`SwTabFrame::CalcFlyOffsets`). The reference puts one that meets a
  frame under it or narrows it; the port leaves it where it stands.
- ODF's `AddParaTableSpacingAtStart` = false drops the space above the first paragraph of a page only, not of a frame,
  a cell or a running head (`odt/imageWithCaption.odt`, 6 pt).
- A right or centred label in ODF's old label-width-and-position mode is drawn from the left.
- `info-bulletin-601.doc` page 6 states its cells centred, and LibreOffice imports them so and draws them at the top.
  The port centres them, as the file says.
- A break that clears floating objects is read from DOCX only, not from `sprmCLbcCRJ`, RTF's `\lbr` or ODF's `loext:clear`.
- A `.doc` freeform (`pVertices`) is drawn as its rectangle. A StarView metafile is drawn without its gradients, hatches,
  free-form clips and nested pictures.
- A character such as U+2103 is East Asian to LibreOffice and takes that font, whose line is taller
  (`1228841571067_2009_TPPT_13.doc`). The port draws it from the paragraph's own font's fallback.
