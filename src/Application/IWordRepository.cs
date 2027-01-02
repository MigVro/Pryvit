using Domain;

namespace Application;

public enum UpdateResult { Saved, Duplicate, NotFound }

/// <param name="GroupId">Null for the words of every group and of none.</param>
public record DueWordsQuery(Guid OwnerId, DateTime Now, int Limit, int? GroupId, ReviewDirection Direction)
{
    public GrammaticalCase? Case => CaseDrill.Case(Direction);

    public GrammaticalNumber Number => CaseDrill.Number(Direction);

    public VerbTense? Tense => VerbDrill.Tense(Direction);

    /// <summary>The drill that asks for the verb of the other aspect.</summary>
    public bool Partner => Direction == ReviewDirection.VerbAspect;

    /// <summary>The drill that asks for the noun after a number.</summary>
    public bool Numeral => Direction == ReviewDirection.Numeral;

    /// <summary>The drill that asks for the noun after a preposition.</summary>
    public bool Preposition => Direction == ReviewDirection.Preposition;

    /// <summary>The drill that asks for мій, моя or моє before the noun.</summary>
    public bool Gender => Direction == ReviewDirection.Gender;

    /// <summary>The drill that asks for the noun's declension group.</summary>
    public bool Declension => Direction == ReviewDirection.Declension;

    public GrammaticalCase? AdjectiveCase => AdjectiveDrill.Case(Direction);
}

public interface IWordRepository
{
    Task<IReadOnlyList<Word>> ListAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>
    /// The owner's translated words that are due in this direction, longest waiting first.
    /// For a case drill only the words that are nouns with a form in that case, for a verb drill only verbs with
    /// a form in that tense, for the aspect drill only verbs with a partner,
    /// for the numeral drill only nouns with both plural forms it asks for,
    /// for an adjective drill only adjectives with a form in that case,
    /// for the preposition drill only nouns with a singular form, for the gender drill only nouns with one gender,
    /// for the declension drill only those of them with a genitive singular.
    /// </summary>
    Task<IReadOnlyList<Word>> ListDueAsync(DueWordsQuery query, CancellationToken cancellationToken);

    /// <returns>Null when the word hasn't been reviewed in this direction. Doesn't check the owner.</returns>
    Task<WordReview?> GetReviewAsync(int wordId, ReviewDirection direction, CancellationToken cancellationToken);

    Task SaveReviewAsync(WordReview review, CancellationToken cancellationToken);

    /// <summary>Makes the word due like a new one in every direction, keeping its boxes.</summary>
    /// <returns>False when the owner has no word with this ID.</returns>
    Task<bool> MakeDueAsync(int id, Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Takes every word of the owner's group back to box 0 in every direction, due like a new one.</summary>
    /// <returns>The number of words reset.</returns>
    Task<int> ResetGroupAsync(int groupId, Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Saves the word in its <see cref="Word.Groups"/>, creating the names the owner doesn't have yet.</summary>
    /// <returns>False when the owner already has this word.</returns>
    Task<bool> AddAsync(Word word, CancellationToken cancellationToken);

    /// <summary>
    /// Saves an edited word's text and translation. Audio is written and review progress deleted only for a new word,
    /// so an edit can't revert a review or audio link saved since the word was read.
    /// A generated sentence is dropped when the stored translation changes, as in <see cref="Word.Edit"/>.
    /// </summary>
    Task<UpdateResult> UpdateAsync(Word word, bool isNewWord, CancellationToken cancellationToken);

    /// <summary>Puts the word in exactly these groups, creating the names the owner doesn't have yet.</summary>
    /// <returns>False when the owner no longer has the word.</returns>
    Task<bool> SetGroupsAsync(Word word, IReadOnlyList<string> names, CancellationToken cancellationToken);

    Task<IReadOnlyList<WordGroup>> ListGroupsAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <returns>Duplicate when the owner has another group with this name.</returns>
    Task<UpdateResult> RenameGroupAsync(WordGroup group, CancellationToken cancellationToken);

    /// <summary>Deletes the group only; its words stay.</summary>
    /// <returns>False when the owner has no group with this ID.</returns>
    Task<bool> DeleteGroupAsync(int id, Guid ownerId, CancellationToken cancellationToken);

    /// <returns>False when the owner has no word with this ID.</returns>
    Task<bool> DeleteAsync(int id, Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Deletes all the owner's words, groups and imported words.</summary>
    /// <returns>The audio blobs the deleted words pointed to.</returns>
    Task<IReadOnlyList<string>> DeleteAllAsync(Guid ownerId, CancellationToken cancellationToken);

    Task<Word?> GetAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the uploaded words as waiting. Skips those that already wait; a word the owner
    /// already has only gets the file's groups added to it. A word is the same when its spelling is, unless both
    /// have a translation and they differ: that is another meaning.
    /// A word added earlier from a file and deleted since waits again.
    /// </summary>
    /// <returns>The number of words now waiting that weren't before.</returns>
    Task<int> SaveImportsAsync(Guid ownerId, IReadOnlyList<ImportedWord> imports, CancellationToken cancellationToken);

    /// <summary>Every owner's waiting words, in the order they were uploaded.</summary>
    Task<IReadOnlyList<ImportedWord>> ListWaitingImportsAsync(int limit, CancellationToken cancellationToken);

    Task<int> CountWaitingImportsAsync(Guid ownerId, CancellationToken cancellationToken);

    Task SetImportAddedAsync(int importId, DateTime addedAt, CancellationToken cancellationToken);

    /// <returns>The stressed spelling of each key that has one, see <see cref="StressForm"/>.</returns>
    Task<IReadOnlyDictionary<string, string>> GetStressFormsAsync(
        IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <returns>The singular forms of these nouns in this case, without the alternative ones.</returns>
    Task<IReadOnlyList<NounForm>> GetNounFormsAsync(
        IReadOnlyCollection<string> lemmas, GrammaticalCase grammaticalCase, GrammaticalNumber number,
        CancellationToken cancellationToken);

    /// <summary>The accepted forms of these verbs in a tense, for every subject, the ones to show first.</summary>
    Task<IReadOnlyList<VerbForm>> GetVerbFormsAsync(
        IReadOnlyCollection<string> lemmas, VerbTense tense, CancellationToken cancellationToken);

    /// <summary>The forms to show, of every case.</summary>
    Task<IReadOnlyList<NounForm>> GetSingularNounFormsAsync(
        IReadOnlyCollection<string> lemmas, CancellationToken cancellationToken);

    Task<IReadOnlyList<AdjectiveForm>> GetAdjectiveFormsAsync(
        IReadOnlyCollection<string> lemmas, GrammaticalCase grammaticalCase, CancellationToken cancellationToken);

    Task<IReadOnlyList<NounGender>> GetNounGendersAsync(
        IReadOnlyCollection<string> lemmas, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerbPartner>> GetVerbPartnersAsync(
        IReadOnlyCollection<string> lemmas, CancellationToken cancellationToken);

    /// <summary>
    /// Sets the translation only if the word still has none, so a translation the user entered meanwhile wins,
    /// and still reads <paramref name="ukrainian"/>, so an edited word doesn't get the old one's translation.
    /// </summary>
    Task SetTranslationAsync(int id, string ukrainian, string translation, CancellationToken cancellationToken);

    /// <summary>Links the audio only if the word still reads <paramref name="ukrainian"/>.</summary>
    Task SetAudioAsync(int id, string ukrainian, string audioBlobName, CancellationToken cancellationToken);

    /// <summary>Saves the sentence only if the word still has none and still reads <paramref name="ukrainian"/>.</summary>
    Task SetSentenceAsync(int id, string ukrainian, ExampleSentence sentence, CancellationToken cancellationToken);

    /// <summary>Saves the translation only if the word's sentence still reads <paramref name="sentence"/> and has none.</summary>
    Task SetSentenceTranslationAsync(int id, string sentence, string translation, CancellationToken cancellationToken);

    /// <summary>Links the audio only if the word's sentence still reads <paramref name="sentence"/>.</summary>
    Task SetSentenceAudioAsync(int id, string sentence, string audioBlobName, CancellationToken cancellationToken);

    /// <summary>Marks the word processed only if it still reads <paramref name="ukrainian"/>.</summary>
    Task SetProcessedAsync(int id, string ukrainian, DateTime processedAt, CancellationToken cancellationToken);
}
