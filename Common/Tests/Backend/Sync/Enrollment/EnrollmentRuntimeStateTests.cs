using PasswordManagerLocal.Common.Backend.Internal.Enrollment;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using MSTestAssert = Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace PasswordManagerLocal.Common.Tests.Backend.Sync.Enrollment;

[TestClass]
public sealed class EnrollmentRuntimeStateTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public void ActivateAndDeactivate_AreIdempotent()
    {
        var state = new EnrollmentRuntimeState();

        MSTestAssert.IsFalse(state.IsActive);

        state.Activate();
        state.Activate();
        MSTestAssert.IsTrue(state.IsActive);

        state.Deactivate();
        state.Deactivate();
        MSTestAssert.IsFalse(state.IsActive);
    }
}
