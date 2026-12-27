namespace CoffeeCodex.Application.Profiles;

public interface IAccountDeletion
{
    /// <summary>
    /// Deletes everything of one person. The sign-in itself stays with the sign-in provider.
    /// Safe to repeat when it stopped halfway.
    /// </summary>
    /// <param name="keepRecipes">Leaves their live recipes for others, with their photos and without their name.</param>
    Task DeleteAsync(string subject, bool keepRecipes, CancellationToken cancellationToken);
}
