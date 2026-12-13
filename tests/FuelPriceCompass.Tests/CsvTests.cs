using System.Text;
using FuelPriceCompass.Api.Services;

namespace FuelPriceCompass.Tests;

public class CsvTests
{
    [Fact]
    public void Output_starts_with_a_utf8_bom_so_excel_reads_estonian_letters()
    {
        var bytes = Csv.Build(["a"], []);

        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes.Take(3));
    }

    [Fact]
    public void Numbers_use_a_dot_whatever_the_machine_locale()
    {
        Assert.Equal("1.955", Csv.Number(1.955m));
        Assert.Equal("2", Csv.Number(2.0000m));
    }

    [Fact]
    public void Fields_with_separators_are_quoted_and_quotes_doubled()
    {
        Assert.Equal("\"a,b\"", Csv.Escape("a,b"));
        Assert.Equal("\"say \"\"hi\"\"\"", Csv.Escape("say \"hi\""));
        Assert.Equal("plain", Csv.Escape("plain"));
    }

    [Fact]
    public void Rows_are_written_one_per_line_with_the_header_first()
    {
        var text = Encoding.UTF8.GetString(Csv.Build(["week", "price"], [["2026-12-07", "1.955"]]));

        Assert.Equal("week,price\r\n2026-12-07,1.955\r\n", text.TrimStart('﻿'));
    }
}
