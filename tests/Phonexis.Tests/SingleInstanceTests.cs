using Phonexis.Services;

namespace Phonexis.Tests;

public class SingleInstanceTests
{
    [Fact]
    public async Task Second_launch_hands_its_file_to_the_first()
    {
        using var temp = new TempFolder();
        using var first = new SingleInstance(temp.Path);
        using var second = new SingleInstance(temp.Path);
        Assert.True(first.IsFirst);
        Assert.False(second.IsFirst);

        var received = new TaskCompletionSource<string>();
        first.Listen(m => received.TrySetResult(m));

        var list = Path.Combine(temp.Path, "Friday set.phonexis");
        Assert.True(second.SendToFirst(list));
        Assert.Equal(list, await received.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Launch_without_a_file_only_activates()
    {
        using var temp = new TempFolder();
        using var first = new SingleInstance(temp.Path);
        using var second = new SingleInstance(temp.Path);
        var received = new TaskCompletionSource<string>();
        first.Listen(m => received.TrySetResult(m));

        Assert.True(second.SendToFirst(null));
        Assert.Equal(SingleInstance.ActivateMessage, await received.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Another_data_folder_is_another_instance()
    {
        using var a = new TempFolder();
        using var b = new TempFolder();
        using var first = new SingleInstance(a.Path);
        using var other = new SingleInstance(b.Path);
        Assert.True(other.IsFirst);
        Assert.NotEqual(SingleInstance.InstanceId(a.Path), SingleInstance.InstanceId(b.Path));
        Assert.Equal(SingleInstance.InstanceId(a.Path), SingleInstance.InstanceId(a.Path + "\\"));
    }

    [Fact]
    public void Nobody_listening_means_start_normally()
    {
        using var temp = new TempFolder();
        using var lonely = new SingleInstance(temp.Path);
        Assert.False(lonely.SendToFirst("x", timeoutMs: 200));
    }
}
