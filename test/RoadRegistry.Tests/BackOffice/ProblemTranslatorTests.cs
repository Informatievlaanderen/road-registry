namespace RoadRegistry.Tests.BackOffice;

using CommandHandling.Actions.ChangeRoadNetwork.ValueObjects;
using RoadRegistry.BackOffice;
using RoadRegistry.BackOffice.DutchTranslations;
using RoadRegistry.BackOffice.Messages;
using RoadRegistry.Infrastructure.DutchTranslations;
using RoadRegistry.Infrastructure.Messages;
using ValueObjects.ProblemCodes;
using InwinningRoadSegmentsMissingFromUpload = RoadRegistry.ValueObjects.Problems.InwinningRoadSegmentsMissingFromUpload;
using ProblemSeverity = RoadRegistry.Infrastructure.Messages.ProblemSeverity;

public class ProblemTranslatorTests
{
    private readonly ITestOutputHelper _testOutputHelper;

    public ProblemTranslatorTests(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
    }

    public static TheoryData<string> GeometryProblemCodesRaisedWithoutAnIdentifier =>
    [
        ProblemCode.RoadSegment.Geometry.VerticesTooClose.ToString(),
        ProblemCode.RoadSegment.Geometry.LineCountMismatch.ToString(),
        ProblemCode.RoadSegment.Geometry.StartEqualsEnd.ToString()
    ];

    [Theory]
    [MemberData(nameof(GeometryProblemCodesRaisedWithoutAnIdentifier))]
    public void GeometryProblemsAreTranslatedWhicheverIdentifierTheyCarry(string problemCode)
    {
        // ValidateRoadSegmentGeometryDomainV2 raises these bare; they pick up a WegsegmentId when collected under a
        // road segment's problem context, and older callers pass an Identifier. Reading a parameter that is not there
        // throws, which would turn a validation error into a failure to report it at all.
        var translator = WellKnownProblemTranslators.Default;

        string Translate(params ProblemParameter[] parameters) =>
            translator.Translate(new Problem
            {
                Severity = ProblemSeverity.Error,
                Reason = problemCode,
                Parameters = parameters
            }).Message;

        Assert.Contains("id 1", Translate(new ProblemParameter("WegsegmentId", "1")));
        Assert.Contains("id 2", Translate(new ProblemParameter("Identifier", "2")));
        Assert.False(string.IsNullOrWhiteSpace(Translate()));
    }

    [Fact]
    public void GradeSeparatedJunctionNotFoundCarriesItsIdentifier()
    {
        // The requested change knows which junction it could not find; it has to end up in the message,
        // labelled the same way a road segment is (WS_OIDN) so an extract upload points at OK_OIDN.
        string Translate(IProblemTranslator translator, params ProblemParameter[] parameters) =>
            translator.Translate(new Problem
            {
                Severity = ProblemSeverity.Error,
                Reason = ProblemCode.GradeSeparatedJunction.NotFound.ToString(),
                Parameters = parameters
            }).Message;

        Assert.Contains("id 1", Translate(WellKnownProblemTranslators.Default, new ProblemParameter("OngelijkGrondseKruisingId", "1")));
        Assert.Contains("OK_OIDN 1", Translate(WellKnownProblemTranslators.Extract, new ProblemParameter("OngelijkGrondseKruisingId", "1")));
        Assert.Contains("id 2", Translate(WellKnownProblemTranslators.Default, new ProblemParameter("Identifier", "2")));
        Assert.False(string.IsNullOrWhiteSpace(Translate(WellKnownProblemTranslators.Default)));
    }

    [Fact]
    public void EnsureAllProblemCodeHaveADutchTranslation()
    {
        LoadAllProblemCodes();

        var defaultProblemParameters = new Dictionary<ProblemCode, ProblemParameter[]>
        {
            {
                ProblemCode.RoadNode.TypeMismatch, [
                    new ProblemParameter { Name = "RoadNodeId", Value = "1" },
                    new ProblemParameter { Name = "ConnectedSegmentCount", Value = "1" },
                    new ProblemParameter { Name = "Actual", Value = RoadNodeType.EndNode.ToString() }
                ]
            },
            {
                ProblemCode.RoadNode.TypeV2Mismatch, [
                    new ProblemParameter { Name = "RoadNodeId", Value = "1" },
                    new ProblemParameter { Name = "ConnectedSegmentCount", Value = "1" },
                    new ProblemParameter { Name = "Actual", Value = RoadNodeTypeV2.Eindknoop.ToString() }
                ]
            },
            {
                ProblemCode.RoadNode.NotConnectedToAnySegment, [
                    new ProblemParameter { Name = "WegknoopId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadNode.NotCompletedInwinning, [
                    new ProblemParameter { Name = "WegknoopId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadNode.Remove.DoesNotExist, [
                    new ProblemParameter { Name = "WegknoopId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadNode.Remove.IsRemoved, [
                    new ProblemParameter { Name = "WegknoopId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadNode.Remove.CannotBeRemovedByMerging, [
                    new ProblemParameter { Name = "WegknoopId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadSegment.Merge.GeometryDrawMethodNotEqual, [
                    new ProblemParameter { Name = "Wegsegment1Id", Value = "1" },
                    new ProblemParameter { Name = "Wegsegment2Id", Value = "2" }
                ]
            },
            {
                ProblemCode.RoadSegment.Merge.SameStartEndNode, [
                    new ProblemParameter { Name = "Wegsegment1Id", Value = "1" },
                    new ProblemParameter { Name = "Wegsegment2Id", Value = "2" }
                ]
            },
            {
                ProblemCode.RoadSegment.Merge.SelfIntersecting, [
                    new ProblemParameter { Name = "Wegsegment1Id", Value = "1" },
                    new ProblemParameter { Name = "Wegsegment2Id", Value = "2" }
                ]
            },
            {
                ProblemCode.RoadSegment.Merge.MultipleIntersections, [
                    new ProblemParameter { Name = "Wegsegment1Id", Value = "1" },
                    new ProblemParameter { Name = "Wegsegment2Id", Value = "2" },
                    new ProblemParameter { Name = "OtherWegsegmentId", Value = "3" }
                ]
            },
            {
                ProblemCode.RoadNode.ChangeAttributes.NotFound, [
                    new ProblemParameter { Name = "WegknoopId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadNode.ChangeAttributes.IsRemoved, [
                    new ProblemParameter { Name = "WegknoopId", Value = "1" }
                ]
            },
            {
                ProblemCode.GradeJunction.DoesNotExist, [
                    new ProblemParameter { Name = "GelijkGrondseKruisingId", Value = "1" }
                ]
            },
            {
                ProblemCode.GradeSeparatedJunction.DoesNotExist, [
                    new ProblemParameter { Name = "OngelijkGrondseKruisingId", Value = "1" }
                ]
            },
            {
                ProblemCode.GradeSeparatedJunction.RoadSegmentDoesNotBelong, [
                    new ProblemParameter { Name = "WegsegmentId", Value = "1" },
                    new ProblemParameter { Name = "OngelijkGrondseKruisingId", Value = "2" }
                ]
            },
            {
                ProblemCode.GradeSeparatedJunction.IsRemoved, [
                    new ProblemParameter { Name = "OngelijkGrondseKruisingId", Value = "1" }
                ]
            },
            {
                ProblemCode.GradeJunction.IsRemoved, [
                    new ProblemParameter { Name = "GelijkGrondseKruisingId", Value = "1" }
                ]
            },
            {
                ProblemCode.GradeJunction.RoadSegmentDoesNotBelong, [
                    new ProblemParameter { Name = "WegsegmentId", Value = "1" },
                    new ProblemParameter { Name = "GelijkGrondseKruisingId", Value = "2" }
                ]
            },
            {
                ProblemCode.RoadNode.IsNotAllowed, [
                    new ProblemParameter { Name = "WegknoopId", Value = "1" }
                ]
            },
            {
                ProblemCode.StreetName.RegistryUnexpectedError, [
                    new ProblemParameter { Name = "StatusCode", Value = "500" }
                ]
            },
            {
                ProblemCode.RoadNetwork.Disconnected, [
                    new ProblemParameter { Name = "StartNodeId", Value = "1" },
                    new ProblemParameter { Name = "EndNodeId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadSegment.MaintenanceAuthority.NotKnown, [
                    new ProblemParameter { Name = "OrganizationId", Value = "ABC" }
                ]
            },
            {
                ProblemCode.RoadSegment.NotRemovedBecauseCategoryIsInvalid, [
                    new ProblemParameter { Name = "Identifier", Value = "1" },
                    new ProblemParameter { Name = "Category", Value = "abc" }
                ]
            },
            {
                ProblemCode.RoadSegment.DuplicateIntersections, [
                    new ProblemParameter { Name = "WegsegmentId", Value = "1" },
                    new ProblemParameter { Name = "IntersectingWegsegmentId", Value = "2" }
                ]
            },
            {
                ProblemCode.RoadSegment.PartiallyOverlapsWithAnotherRoadSegment, [
                    new ProblemParameter { Name = "WegsegmentId", Value = "1" },
                    new ProblemParameter { Name = "OtherWegsegmentId", Value = "2" }
                ]
            },
            {
                ProblemCode.RoadSegment.OverlapsWithInwinningszone, [
                    new ProblemParameter { Name = "WegsegmentId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadSegment.IsInInwinning, [
                    new ProblemParameter { Name = "WegsegmentId", Value = "1" }
                ]
            },
            {
                ProblemCode.RoadSegment.StartPoint.MeasureValueNotEqualToZero, [
                    new ProblemParameter("Identifier", "1"),
                    new ProblemParameter("PointX", "1.0"),
                    new ProblemParameter("PointY", "1.0"),
                    new ProblemParameter("Measure", "34"),
                    new ProblemParameter("Length", "234.4")
                ]
            },
            {
                ProblemCode.RoadSegment.EndPoint.MeasureValueNotEqualToLength, [
                    new ProblemParameter("Identifier", "1"),
                    new ProblemParameter("PointX", "1.0"),
                    new ProblemParameter("PointY", "1.0"),
                    new ProblemParameter("Measure", "34"),
                    new ProblemParameter("Length", "234.4")
                ]
            },
            {
                ProblemCode.RoadSegment.Point.MeasureValueDoesNotIncrease, [
                    new ProblemParameter("Identifier", "1"),
                    new ProblemParameter("PointX", "1.0"),
                    new ProblemParameter("PointY", "1.0"),
                    new ProblemParameter("Measure", "34"),
                    new ProblemParameter("PreviousMeasure", "34")
                ]
            },
            {
                ProblemCode.RoadSegment.Point.MeasureValueOutOfRange, [
                    new ProblemParameter("Identifier", "1"),
                    new ProblemParameter("PointX", "1.0"),
                    new ProblemParameter("PointY", "1.0"),
                    new ProblemParameter("Measure", "34"),
                    new ProblemParameter("MeasureLowerBoundary", "34"),
                    new ProblemParameter("MeasureUpperBoundary", "34")
                ]
            },
            {
                ProblemCode.RoadSegment.Geometry.LengthLessThanMinimum, [
                    new ProblemParameter("Identifier", "1"),
                    new ProblemParameter("Minimum", "1.0")
                ]
            },
            {
                ProblemCode.RoadSegment.Geometry.LengthTooLong, [
                    new ProblemParameter("Identifier", "1"),
                    new ProblemParameter("TooLongSegmentLength", "100000.0")
                ]
            },
            {
                ProblemCode.RoadSegment.Geometry.VerticesTooClose, [
                    new ProblemParameter("Identifier", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Geometry.LineCountMismatch, [
                    new ProblemParameter("Identifier", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Geometry.Taken, [
                    new ProblemParameter("WegsegmentId", "1"),
                    new ProblemParameter("ByOtherWegsegmentId", "2")
                ]
            },
            {
                ProblemCode.RoadSegment.Geometry.StartEqualsEnd, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Category.NotChangedBecauseCurrentIsNewerVersion, [
                    new ProblemParameter("Identifier", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.StreetName.Left.NotProposedOrCurrent, [
                    new ProblemParameter("SegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.StreetName.Left.NotFound, [
                    new ProblemParameter("SegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.StreetName.Left.NotValid, [
                    new ProblemParameter("SegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.StreetName.Right.NotProposedOrCurrent, [
                    new ProblemParameter("SegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.StreetName.Right.NotFound, [
                    new ProblemParameter("SegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.StreetName.Right.NotValid, [
                    new ProblemParameter("SegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.NotCompletedInwinning, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.ChangeAttributes.StatusNotValid, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.ChangeGeometryDrawMethod.StatusNotValid, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.ChangeGeometry.StatusNotValid, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.ChangeStatus.StatusNotValid, [
                    new ProblemParameter("WegsegmentId", "1"),
                    new ProblemParameter("RequiredStatus", "gerealiseerd")
                ]
            },
            {
                ProblemCode.RoadSegment.CorrectFromRealizedToPlanned.StatusNotValid, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Realize.StatusNotValid, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.MeasuredNotAllowed, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.IsRemoved, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadNode.IsRemoved, [
                    new ProblemParameter("WegknoopId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.OutlinedNotAllowed, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Realize.NoRoadNodeInReach, [
                    new ProblemParameter("MaximumDistance", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.ChangeGeometry.MeasuredNotAllowed, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.ChangeGeometry.OutlinedNotAllowed, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.ChangeGeometry.PointTooCloseToRoadNode, [
                    new ProblemParameter("WegsegmentId", "1"),
                    new ProblemParameter("RoadNodeId", "1"),
                    new ProblemParameter("MinimumDistance", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.ChangeGeometry.RoadNodeMovedTooFar, [
                    new ProblemParameter("WegsegmentId", "1"),
                    new ProblemParameter("RoadNodeId", "1"),
                    new ProblemParameter("MaximumDistance", "20")
                ]
            },
            {
                ProblemCode.RoadSegment.Split.NotFound, [
                    new ProblemParameter("Identifier", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Split.StatusNotValid, [
                    new ProblemParameter("Identifier", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Split.PositionTooFarFromRoadSegment, [
                    new ProblemParameter("MaximumDistance", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Split.PositionTooCloseToStartVertex, [
                    new ProblemParameter("MinimumDistance", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.Split.PositionTooCloseToEndVertex, [
                    new ProblemParameter("MinimumDistance", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.SplitByJunction.RoadSegmentNotFound, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.SplitByJunction.StatusNotValid, [
                    new ProblemParameter("WegsegmentId", "1")
                ]
            },
            {
                ProblemCode.RoadSegment.SplitByJunction.NoJunctionBetweenRoadSegments, [
                    new ProblemParameter("Wegsegment1Id", "1"),
                    new ProblemParameter("Wegsegment2Id", "2")
                ]
            },
            {
                ProblemCode.GradeSeparatedJunction.LowerSegmentMissing, [
                    new ProblemParameter("RoadSegmentId", "1")
                ]
            },
            {
                ProblemCode.GradeSeparatedJunction.UpperSegmentMissing, [
                    new ProblemParameter("RoadSegmentId", "1")
                ]
            },
            {
                ProblemCode.GradeSeparatedJunction.UpperAndLowerDoNotIntersect, [
                    new ProblemParameter("UpperRoadSegmentId", "1"),
                    new ProblemParameter("LowerRoadSegmentId", "2")
                ]
            },
            {
                ProblemCode.GradeSeparatedJunction.NotUnique, [
                    new ProblemParameter("GradeSeparatedJunctionId", "1"),
                    new ProblemParameter("OtherGradeSeparatedJunctionId", "2"),
                ]
            },
            {
                ProblemCode.Upload.InwinningRoadSegmentsMissing, [
                    new ProblemParameter(InwinningRoadSegmentsMissingFromUpload.ParameterName.RoadSegmentIds, "1, 2")
                ]
            },
            {
                ProblemCode.Upload.InwinningSchijnknopenNotProcessed, [
                    new ProblemParameter("RoadNodeIds", "1, 2")
                ]
            },
        };

        var allValues = ProblemCode.GetValues();
        Assert.NotEmpty(allValues);

        var invalidProblemCodes = new List<ProblemCode>();

        foreach (var problemCode in allValues)
        {
            var parameters = defaultProblemParameters.ContainsKey(problemCode)
                ? defaultProblemParameters[problemCode]
                : new ProblemParameter[10].Select(_ => new ProblemParameter()).ToArray();

            var problem = new Problem
            {
                Severity = ProblemSeverity.Error,
                Reason = problemCode,
                Parameters = parameters
            };
            try
            {
                var translator = WellKnownProblemTranslators.Default;
                var problemTranslation = translator.Translate(problem);
                if (problemTranslation.Message == ((ProblemTranslatorBase)translator).CreateMissingTranslation(problem).Message)
                {
                    invalidProblemCodes.Add(problemCode);
                }
            }
            catch(Exception ex)
            {
                _testOutputHelper.WriteLine($"Failed trying to translate problem {problemCode}: {ex}");
                invalidProblemCodes.Add(problemCode);
            }
        }

        foreach (var problemCode in invalidProblemCodes.OrderBy(x => x.ToString()))
        {
            _testOutputHelper.WriteLine($"Missing translation: {problemCode}");
        }

        Assert.Empty(invalidProblemCodes);
    }

    private void LoadAllProblemCodes()
    {
        var problemCodeType = typeof(ProblemCode);
        var subClassTypes = problemCodeType.Assembly
            .GetTypes()
            .Where(x => x.IsNested && x.FullName!.StartsWith($"{problemCodeType}+"))
            .ToArray();

        foreach (var subClassType in subClassTypes)
        {
            var field = subClassType.GetFields().FirstOrDefault();
            if (field is not null)
            {
                field.GetValue(null);
            }
        }
    }
}
