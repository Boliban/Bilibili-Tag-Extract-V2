namespace BilibiliTagExtract.App.ViewModels;

public abstract class PageViewModel : ViewModelBase
{
    public abstract string Eyebrow { get; }

    public abstract string Title { get; }

    public abstract string Description { get; }
}
