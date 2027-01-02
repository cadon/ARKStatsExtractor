using System.Collections.Generic;
using System.Linq;
using ASB.UI.Services;
using Microsoft.AspNetCore.Components;

namespace ASB.UI.Components
{
    /// <summary>
    /// Input with a label, an optional hint and the error of the surrounding <see cref="ErrorForm"/>.
    /// </summary>
    public abstract class FieldBase : ComponentBase
    {
        [CascadingParameter] protected IReadOnlyList<FieldError> Errors { get; set; }

        [Parameter, EditorRequired] public string Id { get; set; }
        [Parameter, EditorRequired] public string Label { get; set; }
        [Parameter] public string Hint { get; set; }
        [Parameter] public string Class { get; set; }

        protected string Error => Errors?.FirstOrDefault(e => e.Id == Id)?.Message;
        protected string Invalid => Error == null ? null : "true";

        protected string DescribedBy
        {
            get
            {
                var ids = new[] { Error == null ? null : Id + "-e", Hint == null ? null : Id + "-h" }.Where(i => i != null).ToArray();
                return ids.Length == 0 ? null : string.Join(" ", ids);
            }
        }
    }
}
