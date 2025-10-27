namespace Microsoft.InformationProtection.App
{
    using System;
    using System.Runtime.InteropServices;
    using System.Runtime.InteropServices.ComTypes;
    using System.Text;
    using System.Threading;
    using System.Windows;
    using Microsoft.InformationProtection.Lib.Extensions;
    using Microsoft.InformationProtection.Lib.PInvoke.ComImports;
    using Microsoft.InformationProtection.Lib.PInvoke.UnsafeNativeMethods;
    using IDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

    public abstract class MenuItem : IDropTarget
    {
        public void Drop(IDataObject dataObject, uint keyState, Point pt, ref uint effect)
        {
            Action execute = () => Execute(dataObject);
            execute.InvokeAsync(ApartmentState.STA);
            Program.WaitHandle.Set();
        }

        private void Execute(IDataObject dataObject)
        {
            const int cfhDrop = 15;

            var format = new FORMATETC
            {
                cfFormat = cfhDrop,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                tymed = TYMED.TYMED_HGLOBAL
            };

            STGMEDIUM medium;
            dataObject.GetData(ref format, out medium);
            try
            {
                int fileCount = UnsafeShell32NativeMethods.DragQueryFile(new HandleRef(this, medium.unionmember), -1, null, 0);
                var fileNames = new string[fileCount];

                for (int i = 0; i < fileCount; i++)
                {
                    int size = UnsafeShell32NativeMethods.DragQueryFile(new HandleRef(this, medium.unionmember), i, null, 0);
                    if (size > 0)
                    {
                        StringBuilder fileName = new StringBuilder(size + 1);
                        if (UnsafeShell32NativeMethods.DragQueryFile(new HandleRef(this, medium.unionmember), i, fileName, fileName.Capacity) > 0)
                            fileNames[i] = fileName.ToString();
                    }
                }

                Execute(fileNames);
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Unexpected error occured"); // do not throw since we are called from a thread.
            }
            finally
            {
                UnsafeOle32NativeMethods.ReleaseStgMedium(ref medium);
            }
        }

        internal abstract void Execute(string[] fileNames);

        #region Not Implemented

        public void DragEnter(IDataObject dataObject, uint keyState, Point pt, ref uint effect)
        {
        }

        public void DragOver(uint keyState, Point pt, ref uint effect)
        {
        }

        public void DragLeave()
        {
        }

        #endregion
    }
}