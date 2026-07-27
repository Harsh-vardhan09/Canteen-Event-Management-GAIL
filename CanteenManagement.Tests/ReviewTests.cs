using CanteenManagement.Client.Features.Requests.Review;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class ReviewTests
{
    [Fact]
    public async Task Review_BeforeCompleted_IsBlocked()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var (id, status) = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.StaffEmpNo, ids);
        Assert.Equal(RequestStatus.PendingLead, status);

        var outcome = await new ReviewHandler(t.NewContext()).SubmitAsync(id, ids.StaffEmpNo, 1, rating: 5, comment: "nice");

        Assert.Equal(ReviewOutcome.NotCompleted, outcome);
        Assert.False(await t.NewContext().RequestReviews.AnyAsync(r => r.RequestId == id));
    }

    [Fact]
    public async Task Review_OnCompleted_Succeeds_ThenSecondReviewBlocked()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var id = await Scenario.ToCompleted(t, TestDb.Config(7), ids);

        var first = await new ReviewHandler(t.NewContext()).SubmitAsync(id, ids.StaffEmpNo, 1, rating: 4, comment: "good");
        Assert.Equal(ReviewOutcome.Ok, first);

        var second = await new ReviewHandler(t.NewContext()).SubmitAsync(id, ids.StaffEmpNo, 1, rating: 2, comment: "again");
        Assert.Equal(ReviewOutcome.AlreadyReviewed, second);

        var review = await t.NewContext().RequestReviews.SingleAsync(r => r.RequestId == id);
        Assert.Equal(4, review.Rating); // unchanged by the blocked second attempt
    }

    [Fact]
    public async Task Review_ByNonInitiator_IsRejected()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var id = await Scenario.ToCompleted(t, TestDb.Config(7), ids);

        var outcome = await new ReviewHandler(t.NewContext()).SubmitAsync(id, ids.SeniorEmpNo, 1, rating: 5, comment: "not mine");

        Assert.Equal(ReviewOutcome.NotEligible, outcome);
        Assert.False(await t.NewContext().RequestReviews.AnyAsync(r => r.RequestId == id));
    }

    [Fact]
    public async Task Review_InvalidRating_IsRejected()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var id = await Scenario.ToCompleted(t, TestDb.Config(7), ids);

        Assert.Equal(ReviewOutcome.InvalidRating, await new ReviewHandler(t.NewContext()).SubmitAsync(id, ids.StaffEmpNo, 1, 0, null));
        Assert.Equal(ReviewOutcome.InvalidRating, await new ReviewHandler(t.NewContext()).SubmitAsync(id, ids.StaffEmpNo, 1, 6, null));
    }
}
