using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using ExcelDataReader;
using Newtonsoft.Json;

namespace JSONConverter
{
    public static class ConverterCore
    {
        public static string ConvertFile(string input, string outputDirectory, Action<string> log)
        {
            if (!string.Equals(Path.GetExtension(input), ".xlsx", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Input must be .xlsx: " + input);
            var result = new Dictionary<string, List<Dictionary<string, string>>>();
            using (var stream = File.Open(input, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = ExcelReaderFactory.CreateReader(stream))
            {
                var data = reader.AsDataSet();
                foreach (DataTable sheet in data.Tables)
                {
                    if (sheet.TableName == "overview") continue;
                    if (sheet.Rows.Count < 2) throw new InvalidDataException(sheet.TableName + ": missing header/data.");
                    var headers = new List<string>();
                    var unique = new HashSet<string>(StringComparer.Ordinal);
                    foreach (object value in sheet.Rows[0].ItemArray)
                    {
                        var header = Cell(value);
                        if (header.Length == 0) throw new InvalidDataException(sheet.TableName + ": empty header.");
                        if (!unique.Add(header)) throw new InvalidDataException(sheet.TableName + ": duplicate header " + header);
                        headers.Add(header);
                    }
                    var rows = new List<Dictionary<string, string>>();
                    bool ended = false;
                    for (int r = 1; r < sheet.Rows.Count; r++)
                    {
                        bool empty = true;
                        foreach (object v in sheet.Rows[r].ItemArray) if (Cell(v).Length != 0) empty = false;
                        if (empty) { ended = true; continue; }
                        if (ended) throw new InvalidDataException(sheet.TableName + ": blank row before row " + (r + 1));
                        var row = new Dictionary<string, string>();
                        for (int c = 0; c < headers.Count; c++)
                        {
                            string value = Cell(sheet.Rows[r][c]);
                            if (value.Length == 0)
                                throw new InvalidDataException(sheet.TableName + " row " + (r + 1) + ": empty " + headers[c]);
                            row.Add(headers[c], value);
                        }
                        rows.Add(row);
                    }
                    result.Add(sheet.TableName, rows);
                    if (log != null) log(sheet.TableName + ": " + rows.Count + " rows");
                }
            }
            if (result.Count == 0) throw new InvalidDataException("No data sheets.");
            Directory.CreateDirectory(outputDirectory);
            // Keep the original converter's filename and string-valued JSON contract.
            var destination = Path.Combine(outputDirectory, Path.GetFileName(input) + ".json");
            var temp = destination + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(result, Formatting.Indented), new System.Text.UTF8Encoding(false));
            if (File.Exists(destination)) File.Replace(temp, destination, null);
            else File.Move(temp, destination);
            if (log != null) log("Output: " + Path.GetFullPath(destination));
            return destination;
        }
        static string Cell(object value)
        {
            if (value == null || value == DBNull.Value) return "";
            var formattable = value as IFormattable;
            return formattable == null ? value.ToString() : formattable.ToString(null, CultureInfo.InvariantCulture);
        }
    }
}
