using System.Net;
using System.Net.Http.Json;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Domain.Enums;

namespace PrescriptionManagement.IntegrationTests;

public sealed class PrescriptionLifecycleTests
{
    [Fact]
    public async Task EndToEndSupplyFlow_AllocatesFefo_IdempotentRetry_AppearsInHistoryAndReports()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedBaselineAsync();

        var counter = await StaffClientSession.LoginAndSelectAsync(factory, "s001.example", "G1");

        // 1. Open draft (KAN-4)
        var openRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Post,
            "/api/v1/prescriptions",
            new CustomerMatchRequest("C001", "  alex   example ", new DateOnly(2000, 1, 15))));
        Assert.Equal(HttpStatusCode.Created, openRes.StatusCode);
        var draft = await openRes.Content.ReadFromJsonAsync<PrescriptionRequestDto>();
        Assert.NotNull(draft);
        Assert.Equal(1, draft.Revision);
        Assert.Equal(RequestStates.Draft, draft.State);
        Assert.Equal(NextActions.SelectItem, draft.Next);

        // 2. Read verified profile & medication history (KAN-4 & KAN-5)
        var profileRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Get, "/api/v1/customers/C001", requestIdHeader: draft.RequestId));
        Assert.Equal(HttpStatusCode.OK, profileRes.StatusCode);
        var profile = await profileRes.Content.ReadFromJsonAsync<CustomerProfileDto>();
        Assert.NotNull(profile);
        Assert.Equal(27, profile.Age);
        Assert.Equal(ReviewStatuses.Recorded, profile.Allergies.Status);
        Assert.Single(profile.Allergies.Entries);

        var historyBeforeRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Get, "/api/v1/customers/C001/medication-history", requestIdHeader: draft.RequestId));
        Assert.Equal(HttpStatusCode.OK, historyBeforeRes.StatusCode);
        var historyBefore = await historyBeforeRes.Content.ReadFromJsonAsync<MedicationHistoryDto>();
        Assert.NotNull(historyBefore);
        Assert.Equal(2, historyBefore.Entries.Count);
        Assert.Equal("H02", historyBefore.Entries[0].Reference);

        // 3. Select line: M101 x 5 (requires DOB check -> pendingId, rev 2)
        var patchRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Patch,
            $"/api/v1/prescriptions/{draft.RequestId}",
            new EditRequestDto(1, "M101", 5)));
        Assert.Equal(HttpStatusCode.OK, patchRes.StatusCode);
        var pending = await patchRes.Content.ReadFromJsonAsync<PrescriptionRequestDto>();
        Assert.NotNull(pending);
        Assert.Equal(2, pending.Revision);
        Assert.Equal(RequestStates.PendingId, pending.State);
        Assert.Equal(NextActions.ProductDob, pending.Next);

        // 4. Product DOB pass -> ready
        var dobRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Post,
            $"/api/v1/prescriptions/{draft.RequestId}/verifications",
            new VerificationRequestDto(2, VerificationCheckTypes.ProductDob, Outcome: VerificationOutcomes.Pass)));
        Assert.Equal(HttpStatusCode.OK, dobRes.StatusCode);
        var ready = await dobRes.Content.ReadFromJsonAsync<PrescriptionRequestDto>();
        Assert.NotNull(ready);
        Assert.Equal(RequestStates.Ready, ready.State);
        Assert.Equal(NextActions.Confirm, ready.Next);

        // 5. Confirm -> atomic FEFO deduction (10 -> 5, lowStock warning)
        var confirmRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Post,
            $"/api/v1/prescriptions/{draft.RequestId}/confirm",
            new RevisionRequestDto(2)));
        Assert.Equal(HttpStatusCode.OK, confirmRes.StatusCode);
        var receipt = await confirmRes.Content.ReadFromJsonAsync<ReceiptDto>();
        Assert.NotNull(receipt);
        Assert.Single(receipt.Lines);
        Assert.Equal(10, receipt.Lines[0].UsableBefore);
        Assert.Equal(5, receipt.Lines[0].UsableAfter);
        Assert.True(receipt.Lines[0].LowStock);
        Assert.Equal("Store A · M101 · 5 usable units remaining", receipt.Lines[0].WarningText);

        // 6. Idempotent retry returns the exact same receipt without another deduction
        var retryRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Post,
            $"/api/v1/prescriptions/{draft.RequestId}/confirm",
            new RevisionRequestDto(2)));
        Assert.Equal(HttpStatusCode.OK, retryRes.StatusCode);
        var retryReceipt = await retryRes.Content.ReadFromJsonAsync<ReceiptDto>();
        Assert.NotNull(retryReceipt);
        Assert.Equal(receipt.ReceiptRef, retryReceipt.ReceiptRef);
        Assert.Equal(5, retryReceipt.Lines[0].UsableAfter);

        // 7. GET /prescriptions/{id} recovers completed Request + frozen receipt
        var getReqRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Get, $"/api/v1/prescriptions/{draft.RequestId}"));
        Assert.Equal(HttpStatusCode.OK, getReqRes.StatusCode);
        var recovered = await getReqRes.Content.ReadFromJsonAsync<PrescriptionRequestDto>();
        Assert.NotNull(recovered);
        Assert.Equal(RequestStates.Completed, recovered.State);
        Assert.Equal(receipt.ReceiptRef, recovered.Receipt?.ReceiptRef);

        // 8. Medication history now includes the completed supply
        var historyAfterRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Get, "/api/v1/customers/C001/medication-history", requestIdHeader: draft.RequestId));
        Assert.Equal(HttpStatusCode.OK, historyAfterRes.StatusCode);
        var historyAfter = await historyAfterRes.Content.ReadFromJsonAsync<MedicationHistoryDto>();
        Assert.NotNull(historyAfter);
        Assert.Equal(3, historyAfter.Entries.Count);
        Assert.Equal(HistorySources.Completed, historyAfter.Entries[0].Source);
        Assert.Equal(new DateOnly(2027, 1, 15), historyAfter.Entries[0].TakenOn);

        // 9. Manager report reconciles 1 prescription, 5 units
        var manager = await StaffClientSession.LoginAndSelectAsync(factory, "s006.example", "S006G0", "S006G1");
        var reportRes = await manager.Client.SendAsync(manager.CreateRequest(
            HttpMethod.Get, "/api/v1/reports/prescriptions?from=2027-01-15&to=2027-01-15"));
        Assert.Equal(HttpStatusCode.OK, reportRes.StatusCode);
        var report = await reportRes.Content.ReadFromJsonAsync<PrescriptionReportDto>();
        Assert.NotNull(report);
        Assert.Equal(1, report.TotalPrescriptions);
        Assert.Equal(5, report.TotalUnits);
        Assert.Single(report.Rows);
        Assert.Equal(receipt.ReceiptRef, report.Rows[0].ReceiptRef);
    }

    [Fact]
    public async Task CustomerMatchThrottle_SixthAttemptIn60SecondsReturns429()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedBaselineAsync();
        var counter = await StaffClientSession.LoginAndSelectAsync(factory, "s001.example", "G1");

        for (var i = 0; i < 5; i++)
        {
            var res = await counter.Client.SendAsync(counter.CreateRequest(
                HttpMethod.Post,
                "/api/v1/prescriptions",
                new CustomerMatchRequest("C001", "Wrong Name", new DateOnly(2000, 1, 15))));
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        }

        var sixth = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Post,
            "/api/v1/prescriptions",
            new CustomerMatchRequest("C001", "Alex Example", new DateOnly(2000, 1, 15))));
        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.NotNull(sixth.Headers.RetryAfter);
    }

    [Fact]
    public async Task ProductDobUnavailable_TransitionsToRefusedAndStatusHidesCustomer()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedBaselineAsync();
        var counter = await StaffClientSession.LoginAndSelectAsync(factory, "s001.example", "G1");

        var openRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Post,
            "/api/v1/prescriptions",
            new CustomerMatchRequest("C001", "Alex Example", new DateOnly(2000, 1, 15))));
        var draft = await openRes.Content.ReadFromJsonAsync<PrescriptionRequestDto>();

        await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Patch,
            $"/api/v1/prescriptions/{draft!.RequestId}",
            new EditRequestDto(1, "M101", 1)));

        var refuseRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Post,
            $"/api/v1/prescriptions/{draft.RequestId}/verifications",
            new VerificationRequestDto(2, VerificationCheckTypes.ProductDob, Outcome: VerificationOutcomes.Unavailable)));
        Assert.Equal(HttpStatusCode.OK, refuseRes.StatusCode);
        var refused = await refuseRes.Content.ReadFromJsonAsync<PrescriptionRequestDto>();
        Assert.Equal(RequestStates.Refused, refused!.State);
        Assert.Equal(NextActions.Stop, refused.Next);

        // Status read returns VerificationStatus (non-completed)
        var statusRes = await counter.Client.SendAsync(counter.CreateRequest(
            HttpMethod.Get, $"/api/v1/prescriptions/{draft.RequestId}"));
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);
        var status = await statusRes.Content.ReadFromJsonAsync<VerificationStatusDto>();
        Assert.Equal(RequestStates.Refused, status!.State);
        Assert.Equal(VerificationOutcomes.Unavailable, status.ProductOutcome);
    }
}
