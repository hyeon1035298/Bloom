using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// A table laid out: the page shown, the pager and the column widths (whole numbers adding up to the width).
internal sealed record TablePlan(
    double Width, int RowCount, int PageSize, int PageCount, int Page, int PageNumber, string PageLabel, bool ShowPager, bool HasPrev, bool HasNext,
    int StartRow, int EndRow, int VisibleRowCount, IReadOnlyList<TableColumnPlan> Columns);
