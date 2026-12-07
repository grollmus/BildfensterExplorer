using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.AddIn;
using Siemens.Engineering.AddIn.Menu;

namespace BildfensterExplorer.AddIn
{
    /// <summary>Einstiegspunkt für das Kontextmenü der Projektnavigation.</summary>
    public sealed class AddInProvider : ProjectTreeAddInProvider
    {
        /// <summary>Einzige Membervariable: TiaPortal (keine Engineering-Objekte als Member).</summary>
        private readonly TiaPortal m_TiaPortal;

        public AddInProvider(TiaPortal tiaPortal)
        {
            m_TiaPortal = tiaPortal;
        }

        protected override IEnumerable<ContextMenuAddIn> GetContextMenuAddIns()
        {
            yield return new BildstrukturMenu(m_TiaPortal);
        }
    }
}
