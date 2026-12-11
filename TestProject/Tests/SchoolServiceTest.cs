using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ReFilter.Enums;
using ReFilter.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TestProject.Models;
using TestProject.TestData;
using TestProject.TestServices;

namespace TestProject.Tests
{
    [TestFixture]
    class SchoolServiceTest
    {
        #region Expected rows

        // Expected rows per test case, written directly against the test data (independent of ReFilter)
        private static readonly DateOnly ValidOnSingle = new(1916, 5, 5);

        private static readonly Dictionary<string, Func<School, bool>> ExpectedRows = new()
        {
            ["Mapped: No Filters"] = _ => true,
            ["Mapped: Filter by Address with no Property Filter Config"] = s => s.Address == "School Address 1",
            ["Mapped: Filter by Name(Equals)"] = s => s.Name == "10",
            ["Mapped: Filter by Name(Equals) and Address(Equals)"] = s => s.Name == "10" && s.Address == "10",
            ["Mapped: Filter by IsActive"] = s => s.IsActive,
            ["Mapped: Filter by Name(Contains) and Address(Contains)"] = s => s.Name.Contains("10") && s.Address.Contains("10"),
            ["Mapped: Filter by Name(Not Equal)"] = s => s.Name != "10",
            ["Mapped: Filter by Name(Not Contains)"] = s => !s.Name.Contains("10"),
            ["Mapped: Filter by Name(Not Starts With 10)"] = s => !s.Name.StartsWith("10"),
            ["Mapped: Filter by Name(Not Ends With 10)"] = s => !s.Name.EndsWith("10"),
            ["Mapped: Filter by Id(Greater Than)"] = s => s.Id > 10,
            ["Mapped: Filter by Id(Less Than)"] = s => s.Id < 10,
            ["Mapped: Range Filter by IdRange(BetweenInclusive)"] = s => s.IdRange >= 1 && s.IdRange <= 1,
            ["Mapped: Range Filter by Age(Between Exclusive)"] = s => s.Age > 200 && s.Age < 400,
            ["Mapped: Range Filter by Age(Between Exclusive No Low)"] = s => s.Age < 400,
            ["Mapped: Range Filter by Age(GreaterThen Low Only)"] = s => s.Age > 400,
            ["Mapped: Range Filter by Age(LessThan Low Only)"] = s => s.Age < 200,
            ["Mapped: Range Filter by FoundingDate(GreaterThan Low Only)"] = s => s.FoundingDate > new DateTime(1904, 2, 2),
            ["Mapped: Range Filter by FoundingDate(Equals Low Only)"] = s => s.FoundingDate == new DateTime(1904, 2, 2),
            ["Mapped: Range Filter by FoundingDate(LessThan Low Only)"] = s => s.FoundingDate < new DateTime(1904, 2, 3),
            ["Mapped: Range Filter by ValidOn(LessThan Low Only)"] = s => s.ValidOn < new DateOnly(1904, 2, 3),
            ["Mapped: Range Filter by ValidOnSingle(Exact)"] = s => s.ValidOnSingle == ValidOnSingle,
            ["Mapped: Range Filter by ValidOnSingle(LessThan)"] = s => s.ValidOnSingle < ValidOnSingle,
            ["Mapped: Range Filter by ValidOnSingle(GreaterThan)"] = s => s.ValidOnSingle > ValidOnSingle,
            ["Mapped: Range Filter by ValidOnSingle(Or => LessThan + GreaterThan)"] = s => s.ValidOnSingle != ValidOnSingle,
            ["Mapped: Range Filter by ValidOnSingle(And => LessThan + GreaterThan)"] = _ => false,
            // StudentNamesFilter matches school Name (case-sensitive Contains)
            ["Mapped: Special Filter on StudentName, No Result (And clause)"] = s => s.Name.Contains("SchoolName"),
            ["Mapped: Special Filter on StudentName, Match All (And clause)"] = s => s.Name.Contains("School Name"),
            ["Mapped: Special Filter on StudentName, regular on ValidOnSingle (And clause)"] = s => s.Name.Contains("School Name") && s.ValidOnSingle == ValidOnSingle,
            ["Mapped: Special Filter on StudentName, regular on ValidOnSingle (Or clause)"] = s => s.Name.Contains("School Name") || s.ValidOnSingle == ValidOnSingle,
            ["Country.Alpha2Code: Equals"] = s => s.Country.Alpha2Code == "Alpha2Code 1",
            ["Country.Alpha2Code: Contains"] = s => s.Country.Alpha2Code.Contains("1"),
            ["Country.Alpha2Code: StartsWith"] = s => s.Country.Alpha2Code.StartsWith("Alpha2Code 1"),
            ["Country.Alpha2Code: NotContains"] = s => !s.Country.Alpha2Code.Contains("1"),
            ["Country.Alpha2Code: NotEqual"] = s => s.Country.Alpha2Code != "Alpha2Code 1",
            ["Mapped: Filter by Address with no Property Filter Config (OR)"] = s => s.Address == "School Address 1" || s.ValidOnSingle == ValidOnSingle,
            ["Mapped: Filter by Address with no Property Filter Config (AND)"] = s => s.Address == "School Address 1" && s.ValidOnSingle == ValidOnSingle,
            ["TestCasesFilter: List of PagedRequests using OR and different properties"] = s => s.Address == "School Address 1" || s.ValidOnSingle == ValidOnSingle,
            ["Advanced: Filter by PFC Name(Contains 10)"] = s => s.Name.Contains("10"),
        };

        // Expected order per sort test case; CountrySorter sorts by Country.Alpha2Code, then Address
        private static readonly Dictionary<string, Func<IEnumerable<School>, IEnumerable<School>>> ExpectedOrder = new()
        {
            ["Sort by Name"] = s => s.OrderBy(e => e.Name),
            ["Sort by Special Desc"] = s => s.OrderByDescending(e => e.Country.Alpha2Code).ThenByDescending(e => e.Address),
            ["Sort by Special Asc"] = s => s.OrderBy(e => e.Country.Alpha2Code).ThenBy(e => e.Address),
            ["Sort by Multiple"] = s => s.OrderByDescending(e => e.Name).ThenBy(e => e.Address),
        };

        private static string TestName => TestContext.CurrentContext.Test.Name;

        private static bool ContainsIgnoreCase(string value, string query) => value != null && value.Contains(query, StringComparison.OrdinalIgnoreCase);

        // SearchQuery matches any [ReFilterProperty] string on School, Building or Certificates
        private static bool SearchMatches(School s, string query) =>
            ContainsIgnoreCase(s.Name, query)
            || ContainsIgnoreCase(s.Address, query)
            || ContainsIgnoreCase(s.Building?.Name, query)
            || ContainsIgnoreCase(s.Building?.Orientation, query)
            || ContainsIgnoreCase(s.Building?.BuiltBy, query)
            || (s.Certificates ?? new List<Certificate>()).Any(c => ContainsIgnoreCase(c.Name, query) || ContainsIgnoreCase(c.Publisher, query) || ContainsIgnoreCase(c.Mark, query));

        // RowCount must equal the expected match count; returned rows must be distinct expected matches,
        // as many as fit on the first page (pageSize null = unpaginated, all matches)
        private static void AssertRows(IEnumerable<int> ids, int rowCount, Func<School, bool> expected, int? pageSize)
        {
            var expectedIds = SchoolServiceTestData.Schools.Where(expected).Select(e => e.Id).ToList();
            var actualIds = ids.ToList();

            Assert.That(rowCount, Is.EqualTo(expectedIds.Count), "RowCount");
            Assert.That(actualIds, Is.Unique, "Duplicate rows");
            Assert.That(actualIds, Is.SubsetOf(expectedIds), "Rows that should not match");
            Assert.That(actualIds, Has.Count.EqualTo(pageSize.HasValue ? Math.Min(pageSize.Value, expectedIds.Count) : expectedIds.Count), "Returned row count");
        }

        #endregion Expected rows

        public static IEnumerable<TestCaseData> TestCases
        {
            get
            {
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10 }).Returns(SchoolServiceTestData.Schools.Count).SetName("Mapped: No Filters");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, Where = JObject.Parse("{Address: \"School Address 1\"}") }).Returns(1).SetName("Mapped: Filter by Address with no Property Filter Config");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, Where = JObject.Parse("{Name: 10}") }).Returns(0).SetName("Mapped: Filter by Name(Equals)");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, Where = JObject.Parse("{Name: 10, Address: 10}") }).Returns(0).SetName("Mapped: Filter by Name(Equals) and Address(Equals)");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, Where = JObject.Parse("{IsActive: true}") }).Returns(50).SetName("Mapped: Filter by IsActive");
                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Name: 10, Address: 10}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.Contains,
                            PropertyName = "Name"
                        },
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.Contains,
                            PropertyName = "Address"
                        }
                    }
                }).Returns(2).SetName("Mapped: Filter by Name(Contains) and Address(Contains)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Name: 10}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.NotEqual,
                            PropertyName = "Name"
                        }
                    }
                }).Returns(100).SetName("Mapped: Filter by Name(Not Equal)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Name: 10}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.NotContains,
                            PropertyName = "Name"
                        }
                    }
                }).Returns(98).SetName("Mapped: Filter by Name(Not Contains)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Name: 10}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.NotStartsWith,
                            PropertyName = "Name"
                        }
                    }
                }).Returns(100).SetName("Mapped: Filter by Name(Not Starts With 10)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Name: 10}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.NotEndsWith,
                            PropertyName = "Name"
                        }
                    }
                }).Returns(99).SetName("Mapped: Filter by Name(Not Ends With 10)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Id: 10}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.GreaterThan,
                            PropertyName = "Id"
                        }
                    }
                }).Returns(90).SetName("Mapped: Filter by Id(Greater Than)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Id: 10}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.LessThan,
                            PropertyName = "Id"
                        }
                    }
                }).Returns(9).SetName("Mapped: Filter by Id(Less Than)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{IdRange: { Start: 1, End: 1 }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.BetweenInclusive,
                            PropertyName = "IdRange"
                        }
                    }
                }).Returns(1).SetName("Mapped: Range Filter by IdRange(BetweenInclusive)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Age: { Start: 200, End: 400 }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.BetweenExclusive,
                            PropertyName = "Age"
                        }
                    }
                }).Returns(33).SetName("Mapped: Range Filter by Age(Between Exclusive)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Age: { End: 400 }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.BetweenExclusive,
                            PropertyName = "Age"
                        }
                    }
                }).Returns(67).SetName("Mapped: Range Filter by Age(Between Exclusive No Low)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Age: { Start: 400 }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.GreaterThan,
                            PropertyName = "Age"
                        }
                    }
                }).Returns(32).SetName("Mapped: Range Filter by Age(GreaterThen Low Only)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Age: { Start: 200 }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.LessThan,
                            PropertyName = "Age"
                        }
                    }
                }).Returns(33).SetName("Mapped: Range Filter by Age(LessThan Low Only)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{FoundingDate: { Start: \"1904-02-02\" }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.GreaterThan,
                            PropertyName = "FoundingDate"
                        }
                    }
                }).Returns(99).SetName("Mapped: Range Filter by FoundingDate(GreaterThan Low Only)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{FoundingDate: { Start: \"1904-02-02\" }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.Equals,
                            PropertyName = "FoundingDate"
                        }
                    }
                }).Returns(1).SetName("Mapped: Range Filter by FoundingDate(Equals Low Only)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{FoundingDate: { Start: \"1904-02-03\" }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.LessThan,
                            PropertyName = "FoundingDate"
                        }
                    }
                }).Returns(1).SetName("Mapped: Range Filter by FoundingDate(LessThan Low Only)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{ValidOn: { Start: \"1904-02-03 00:00:00\" }}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.LessThan,
                            PropertyName = "ValidOn"
                        }
                    }
                }).Returns(1).SetName("Mapped: Range Filter by ValidOn(LessThan Low Only)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{ValidOnSingle: \"1916-05-05T00:00:00Z\" }"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.Equals,
                            PropertyName = "ValidOnSingle"
                        }
                    }
                }).Returns(1).SetName("Mapped: Range Filter by ValidOnSingle(Exact)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{ValidOnSingle: \"1916-05-05T00:00:00Z\" }"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.LessThan,
                            PropertyName = "ValidOnSingle"
                        }
                    }
                }).Returns(3).SetName("Mapped: Range Filter by ValidOnSingle(LessThan)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{ValidOnSingle: \"1916-05-05T00:00:00Z\" }"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.GreaterThan,
                            PropertyName = "ValidOnSingle"
                        }
                    }
                }).Returns(96).SetName("Mapped: Range Filter by ValidOnSingle(GreaterThan)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{ValidOnSingle: \"1916-05-05T00:00:00Z\" }"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.GreaterThan,
                            PropertyName = "ValidOnSingle"
                        },
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.LessThan,
                            PredicateOperator = LinqKit.PredicateOperator.Or,
                            PropertyName = "ValidOnSingle"
                        }
                    }
                }).Returns(99).SetName("Mapped: Range Filter by ValidOnSingle(Or => LessThan + GreaterThan)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{ValidOnSingle: \"1916-05-05T00:00:00Z\" }"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.GreaterThan,
                            PropertyName = "ValidOnSingle"
                        },
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.LessThan,
                            PropertyName = "ValidOnSingle"
                        }
                    }
                }).Returns(0).SetName("Mapped: Range Filter by ValidOnSingle(And => LessThan + GreaterThan)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{StudentNames: [ \"SchoolName\" ] }"),
                }).Returns(0).SetName("Mapped: Special Filter on StudentName, No Result (And clause)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{StudentNames: [ \"School Name\" ] }"),
                }).Returns(100).SetName("Mapped: Special Filter on StudentName, Match All (And clause)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{StudentNames: [ \"School Name\" ], ValidOnSingle: \"1916-05-05T00:00:00Z\" }"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.Equals,
                            PropertyName = "ValidOnSingle"
                        }
                    }
                }).Returns(1).SetName("Mapped: Special Filter on StudentName, regular on ValidOnSingle (And clause)");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    PredicateOperator = LinqKit.PredicateOperator.Or,
                    Where = JObject.Parse("{StudentNames: [ \"School Name\" ], ValidOnSingle: \"1916-05-05T00:00:00Z\" }"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.Equals,
                            PropertyName = "ValidOnSingle"
                        }
                    }
                }).Returns(100).SetName("Mapped: Special Filter on StudentName, regular on ValidOnSingle (Or clause)");

                // Country — object-based filter via CountryFilterBuilder routed through FilterObject<Country>
                // FilterRequest (Where) is the bearer of the value; PFC (no Value) provides the operator
                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Country: {Alpha2Code: \"Alpha2Code 1\"}}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            PropertyName = "Country.Alpha2Code",
                            OperatorComparer = OperatorComparer.Equals
                        }
                    }
                }).Returns(1).SetName("Country.Alpha2Code: Equals");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Country: {Alpha2Code: \"1\"}}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            PropertyName = "Country.Alpha2Code",
                            OperatorComparer = OperatorComparer.Contains
                        }
                    }
                }).Returns(20).SetName("Country.Alpha2Code: Contains");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Country: {Alpha2Code: \"Alpha2Code 1\"}}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            PropertyName = "Country.Alpha2Code",
                            OperatorComparer = OperatorComparer.StartsWith
                        }
                    }
                }).Returns(12).SetName("Country.Alpha2Code: StartsWith");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Country: {Alpha2Code: \"1\"}}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            PropertyName = "Country.Alpha2Code",
                            OperatorComparer = OperatorComparer.NotContains
                        }
                    }
                }).Returns(80).SetName("Country.Alpha2Code: NotContains");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    Where = JObject.Parse("{Country: {Alpha2Code: \"Alpha2Code 1\"}}"),
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            PropertyName = "Country.Alpha2Code",
                            OperatorComparer = OperatorComparer.NotEqual
                        }
                    }
                }).Returns(99).SetName("Country.Alpha2Code: NotEqual");
            }
        }

        public static IEnumerable<TestCaseData> TestCasesSearch
        {
            get
            {
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "10" }).Returns(2).SetName("Search Query");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "100" }).Returns(1).SetName("Search Query 100");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "Builder 100" }).Returns(1).SetName("Search SubQuery 1");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "Builder 10" }).Returns(2).SetName("Search SubQuery 2");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "C1100" }).Returns(1).SetName("Search SubQuery Certificates Mark 1");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "C110" }).Returns(2).SetName("Search SubQuery Certificates Mark 2");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "Certificate2 10" }).Returns(2).SetName("Search SubQuery Certificates Name 2");
            }
        }

        public static IEnumerable<TestCaseData> TestCasesSort
        {
            get
            {
                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                        {
                            new PropertyFilterConfig
                            {
                                PropertyName = "Name",
                                SortDirection = SortDirection.ASC
                            }
                        }
                })
                .Returns(100)
                .SetName("Sort by Name");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            PropertyName = "Country",
                            SortDirection = SortDirection.DESC
                        }
                    }
                })
                .Returns(100)
                .SetName("Sort by Special Desc");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            PropertyName = "Country",
                            SortDirection = SortDirection.ASC
                        }
                    }
                })
                .Returns(100)
                .SetName("Sort by Special Asc");

                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            PropertyName = "Name",
                            SortDirection = SortDirection.DESC
                        },
                        new PropertyFilterConfig
                        {
                            PropertyName = "Address",
                            SortDirection = SortDirection.ASC
                        }
                    }
                })
                .Returns(100)
                .SetName("Sort by Multiple");
            }
        }

        public static IEnumerable<TestCaseData> TestCasesFilter
        {
            get
            {
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, Where = JObject.Parse("{Address: \"School Address 1\"}") }).Returns(1).SetName("Mapped: Filter by Address with no Property Filter Config");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, PredicateOperator = LinqKit.PredicateOperator.Or, Where = JObject.Parse("{Address: \"School Address 1\", ValidOnSingle: \"1916-05-05T00:00:00Z\"}") }).Returns(2).SetName("Mapped: Filter by Address with no Property Filter Config (OR)");
                yield return new TestCaseData(new BasePagedRequest { PageIndex = 0, PageSize = 10, Where = JObject.Parse("{Address: \"School Address 1\", ValidOnSingle: \"1916-05-05T00:00:00Z\"}") }).Returns(0).SetName("Mapped: Filter by Address with no Property Filter Config (AND)");
                yield return new TestCaseData(
                    new BasePagedRequest
                    {
                        PageIndex = 0,
                        PageSize = 10,
                        Where = JObject.Parse("{Address: \"School Address 1\"}"),
                        PredicateOperator = LinqKit.PredicateOperator.Or,
                        PagedRequests = new List<PagedRequest>
                        {
                            new PagedRequest
                            {
                                Where = JObject.Parse("{ValidOnSingle: \"1916-05-05T00:00:00Z\"}")
                            }
                        }
                    })
                    .Returns(2)
                    .SetName("TestCasesFilter: List of PagedRequests using OR and different properties");
            }
        }

        public static IEnumerable<TestCaseData> AdvancedTestCases
        {
            get
            {
                yield return new TestCaseData(new BasePagedRequest
                {
                    PageIndex = 0,
                    PageSize = 10,
                    PropertyFilterConfigs = new List<PropertyFilterConfig>
                    {
                        new PropertyFilterConfig
                        {
                            OperatorComparer = OperatorComparer.Contains,
                            PropertyName = "Name",
                            Value = "10"
                        }
                    }
                }).Returns(2).SetName("Advanced: Filter by PFC Name(Contains 10)");

            }
        }

        [Test]
        [TestCaseSource(nameof(TestCases))]
        [Parallelizable(ParallelScope.All)]
        public async Task<int> MappingTests(BasePagedRequest request)
        {
            var unitUnderTest = new SchoolService(SchoolServiceTestData.Schools);
            var result = await unitUnderTest.GetPagedMapped<SchoolViewModel>(request);

            Type type = result.Results.GetType().GetGenericArguments()[0];

            Assert.IsTrue(type == typeof(SchoolViewModel));
            //Assert.IsTrue(result.Results.TrueForAll(s => s.Name == $"{s.FirstName} {s.LastName}"));
            AssertRows(result.Results.Select(e => e.Id), result.RowCount, ExpectedRows[TestName], request.PageSize);

            return result.RowCount;
        }

        [Test]
        public async Task MappingTests_Empty()
        {
            var request = new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "10" };
            var unitUnderTest = new SchoolService(new List<School>());
            var result = await unitUnderTest.GetPagedMapped<SchoolViewModel>(request);

            Type type = result.Results.GetType().GetGenericArguments()[0];

            Assert.IsTrue(type == typeof(SchoolViewModel));
            Assert.IsTrue(result.Results.Count == 0);
            //Assert.IsTrue(result.Results.TrueForAll(s => s.Name == $"{s.FirstName} {s.LastName}"));
        }

        [Test]
        [TestCaseSource(nameof(TestCasesSearch))]
        [Parallelizable(ParallelScope.All)]
        public async Task<int> SearchMappingTests(BasePagedRequest request)
        {
            var unitUnderTest = new SchoolService(SchoolServiceTestData.Schools);
            var result = await unitUnderTest.GetPagedSearchQuery<SchoolViewModel>(request);

            Type type = result.Results.GetType().GetGenericArguments()[0];

            Assert.IsTrue(type == typeof(SchoolViewModel));
            //Assert.IsTrue(result.Results.TrueForAll(s => s.Name == $"{s.FirstName} {s.LastName}"));
            // GetBySearchQuery without applyPagination returns every match
            AssertRows(result.Results.Select(e => e.Id), result.RowCount, s => SearchMatches(s, request.SearchQuery), pageSize: null);

            return result.RowCount;
        }

        // Search-only requests through GetPaged must match GetBySearchQuery
        [Test]
        [TestCaseSource(nameof(TestCasesSearch))]
        [Parallelizable(ParallelScope.All)]
        public async Task<int> SearchOnlyGetPagedTests(BasePagedRequest request)
        {
            var unitUnderTest = new SchoolService(SchoolServiceTestData.Schools);
            var result = await unitUnderTest.GetPaged(request);

            AssertRows(result.Results.Select(e => e.Id), result.RowCount, s => SearchMatches(s, request.SearchQuery), request.PageSize);

            return result.RowCount;
        }

        [Test]
        [TestCaseSource(nameof(TestCasesSort))]
        [Parallelizable(ParallelScope.All)]
        public async Task<int> MappingTestsSort(BasePagedRequest request)
        {
            var unitUnderTest = new SchoolService(SchoolServiceTestData.Schools);
            var result = await unitUnderTest.GetPagedMapped<SchoolViewModel>(request);

            Type type = result.Results.GetType().GetGenericArguments()[0];

            Assert.IsTrue(type == typeof(SchoolViewModel));
            if (request.PropertyFilterConfigs.Any(pfc => pfc.SortDirection == SortDirection.DESC))
            {
                Assert.IsTrue(result.Results.First().Name.Contains("99"));
            }
            else
            {
                Assert.IsTrue(result.Results.First().Name.Contains("1"));
            }

            var expectedPage = ExpectedOrder[TestName](SchoolServiceTestData.Schools).Take(request.PageSize).Select(e => e.Id);
            Assert.That(result.Results.Select(e => e.Id), Is.EqualTo(expectedPage));

            return result.RowCount;
        }

        [Test]
        [TestCaseSource(nameof(TestCasesFilter))]
        [Parallelizable(ParallelScope.All)]
        public async Task<int> MappingTestsFilter(BasePagedRequest request)
        {
            var unitUnderTest = new SchoolService(SchoolServiceTestData.Schools);
            var result = await unitUnderTest.GetPaged(request);

            AssertRows(result.Results.Select(e => e.Id), result.RowCount, ExpectedRows[TestName], request.PageSize);

            return result.RowCount;
        }

        [Test]
        [TestCaseSource(nameof(AdvancedTestCases))]
        [Parallelizable(ParallelScope.All)]
        public async Task<int> MappingTestsAdvanced(BasePagedRequest request)
        {
            var unitUnderTest = new SchoolService(SchoolServiceTestData.Schools);
            var result = await unitUnderTest.GetPaged(request);

            AssertRows(result.Results.Select(e => e.Id), result.RowCount, ExpectedRows[TestName], request.PageSize);

            return result.RowCount;
        }

        [Test]
        public async Task MappingTestsStringSearchInherited()
        {
            var request = new BasePagedRequest { PageIndex = 0, PageSize = 10, SearchQuery = "10" };
            var unitUnderTest = new SchoolService(SchoolServiceTestData.Schools);
            var result = await unitUnderTest.GetCollegePagedSearchQuery<CollegeViewModel>(request);

            Type type = result.Results.GetType().GetGenericArguments()[0];

            Assert.IsTrue(type == typeof(CollegeViewModel));
            Assert.IsTrue(result.Results.Count == 4);
        }
    }
}
