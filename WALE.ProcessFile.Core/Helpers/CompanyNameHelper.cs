using System.Reflection;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Core.Helpers;

public static class CompanyNameHelper
{
    private static HashSet<string>? _firstNames;
    
    public static async Task<HashSet<string>> GetFirstNamesCsvFromFileAsync()
    {
        if (_firstNames != null)
        {
            return _firstNames;
        }
        
        var returnList = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dtStart = DateTime.Now;

        var basePath = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;
        var path = Path.Combine(basePath, "Data/first-names.csv");
        
        using var reader = new StreamReader(path);
        var header = await reader.ReadLineAsync();
        var nameIndex = Array.IndexOf(header!.Split(','), nameof(FirstNamesRow.FirstForename));

        if (nameIndex == -1)
        {
            throw new Exception($"{path} has no {nameof(FirstNamesRow.FirstForename)} column");
        }

        var namesSoFar = returnList.GetAlternateLookup<ReadOnlySpan<char>>();
        var columns = new Range[nameIndex + 2]; // The last one is whatever follows the name

        // Only one column is needed out of a lot of rows, so take it straight from the line - even
        // just parsing every row as CSV is several times slower
        while (reader.ReadLine() is { } line)
        {
            if (line.Contains('"'))
            {
                throw new Exception($"{path} has a quoted value, which is not read here - {line}");
            }

            var row = line.AsSpan();

            if (row.Split(columns, ',') <= nameIndex)
            {
                continue;
            }

            // Most rows repeat a name from another year. The set ignores case.
            var rawName = row[columns[nameIndex]];

            if (rawName.Length <= 2 || namesSoFar.Contains(rawName))
            {
                continue;
            }

            var name = rawName.ToString().ToLower();

            if (FirstNameAvoidWords.Contains(name))
            {
                continue;
            }
            
            returnList.Add(name);
        }

        ConsoleHelper.WriteLine($"INFO - {nameof(CompanyNameHelper)} - Loading FirstNamesCsv took {(DateTime.Now - dtStart).TotalMilliseconds}ms");
        
        _firstNames = returnList;
        return returnList;
    }
    
    public static bool MayBeInitials(string word)
    {
        return word.Length is 2
               && word.All(char.IsUpper);
    }
    
    public static bool StartsWithCompanyOrPersonalPrefix(string? text)
    {
        if (text == null)
        {
            return false;
        }
        
        return Prefixes
            .Any(prefix => text.StartsWith(prefix,
                StringComparison.OrdinalIgnoreCase));
    }
    
    public static bool EndsWithCompanyOrPersonalSuffix(string? text)
    {
        if (text == null)
        {
            return false;
        }
        
        return CompanySuffixes
            .Any(suffix => text.EndsWith(suffix,
                StringComparison.OrdinalIgnoreCase));
    }
    
    private static readonly List<string> Prefixes =
    [
        "department ",
        "university ",
        "mr ",
        "mr. ",
        "mrs ",
        "mrs. ",
        "miss ",
        "miss. ",
        "lord ",
        "lord. ",
        "lady ",
        "lady. "
    ];
    
    public static readonly List<string> CompanySuffixes =
    [
        " agency",
        " limited",
        " charities",
        " ltd",
        " plc",
        " school",
        " corporation",
        " university",
        " and sons",
        " water board",
        " users",
        " estate",
        " quarry",
        " nurseries",
        " esq.", // Personal suffix
        " esq",
        " and son",
        " and partners",
        " farms"
    ];
    
    private static readonly HashSet<string> FirstNameAvoidWords =
    [
        "the", // Too generic
        "po", // PO box
        "mersey", // Geography
        "june", // Month
        "charity", // Company word
        "grant", // Legal word
        "manor", // house name,
        "red", // color, not common name
        "south", // direction
        "north", // direction
        "west", // direction
        "rho", // In postcodes
        "rivers", // water
        "see", // doing word,
        "heh", // Is it a name?
        "you", //  Is it a name?
        "thames", // River
        "fee"
    ];
    
    public static readonly List<string> CompanyWords = ["trading as"];
}