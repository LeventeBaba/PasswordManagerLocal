namespace PasswordManagerLocal.Windows.IPC.Client.Requests;

internal enum IpcRequestSubmissionState
{
    Created,
    Queued,
    Sending,
    Sent,
    Completed
}
