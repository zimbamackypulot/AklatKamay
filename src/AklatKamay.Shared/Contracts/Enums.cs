namespace AklatKamay.Shared.Contracts;

public enum JobStatus { Queued, Processing, Completed, Failed }

public enum JobKind { Merge, Split, Rotate, ImagesToPdf, Compress, ExtractText, Paraphrase, Summarize, Grammar, Translate, Humanize, Detect, Create }

public enum ProviderKind { Auto, Gemini, Ollama, Byok }

public enum ParaphraseMode { Standard, Formal, Simple, Shorten, Expand }

public enum SummaryFormat { Bullets, Paragraph }

public enum TargetLanguage { English, Filipino, Cebuano, Ilocano, Spanish, French, German, Japanese, Korean, Chinese, Arabic }

public enum CreateType { Resume, SocialPost, SlideOutline }

public enum ImagePageSize { FitImage, A4 }

public enum FeedbackType { BugReport, Feedback, FeatureRequest }
