using System.Text.Json.Serialization;
using WALE.ProcessFile.Core.Constants;

namespace WALE.ProcessFile.Core.Models;

public class DocumentLine(
    int lineNumber,
    int pageNumber,
    List<DocumentLineColumn> columns,
    double top,
    double right,
    double bottom,
    double left)
{
    // ReSharper disable once MemberCanBePrivate.Global
    public DocumentLine() : this(
        PositionConstants.UnknownLineNumber,
        PositionConstants.UnknownPageNumber,
        [],
        PositionConstants.UnknownCoordinate,
        PositionConstants.UnknownCoordinate,        
        PositionConstants.UnknownCoordinate,
        PositionConstants.UnknownCoordinate) { }

    [JsonIgnore]
    public string Text
    {
        get
        {
            return Columns.Count switch
            {
                0 => string.Empty,
                1 => Columns[0].Text,
                _ => JoinColumns()
            };
        }
    }

    private string JoinColumns()
    {
        var length = Columns.Count - 1;

        foreach (var column in Columns)
        {
            length += column.TextLength();
        }

        return string.Create(length, Columns, static (span, columnsToJoin) =>
        {
            var position = 0;

            for (var index = 0; index < columnsToJoin.Count; index++)
            {
                if (index > 0)
                {
                    span[position++] = ' ';
                }

                position += columnsToJoin[index].CopyTextTo(span[position..]);
            }
        });
    }

    public int LineNumber { get; set; } = lineNumber;

    public int PageNumber { get; init; } = pageNumber;

    public List<DocumentLineColumn> Columns { get; set; } = columns;

    public DocumentLineWord? FirstWordOrNull() =>
        Columns.FirstOrDefault()?.Words.FirstOrDefault();

    public double? OcrConfidence
    {
        get
        {
            var columnsWithConfidence = Columns
                .Where(column => column.OcrConfidence != null)
                .Select(column => column.OcrConfidence)
                .ToList();

            if (columnsWithConfidence.Count == 0)
            {
                return null;
            }

            var totalConfidence = columnsWithConfidence.Sum(confidence => confidence!.Value);
            return totalConfidence / columnsWithConfidence.Count;
        }
    }
    
    public double Top { get; init; } = top;

    public double Right { get; init; } = right;
    
    public double Bottom { get; init; } = bottom;

    public double Left { get; init; } = left;
    
    public Dictionary<string, object>? AdditionalData { get; set; }
    
    public DocumentLine Clone()
    {
        return Clone(Columns.Select(c => c.Clone()).ToList());
    }

    /// Clones the line but with these columns, rather than a copy of its own
    public DocumentLine Clone(List<DocumentLineColumn> columns)
    {
        // TODO replace with a source generator
        
        return new DocumentLine
        {
            PageNumber = PageNumber,
            LineNumber = LineNumber,
            Columns = columns,
            Top = Top,
            Right = Right,
            Bottom = Bottom,
            Left = Left
        };
    }
}