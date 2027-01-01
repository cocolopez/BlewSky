using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ImplantPlan
{
    /// <summary>
    /// Pila genérica de deshacer / rehacer por "fotos" del estado (snapshots). T es el estado completo que se quiere poder
    /// restaurar (una malla, un conjunto de mallas, un objeto del plan...). Los estados se guardan por referencia, así que
    /// deben tratarse como inmutables: cada operación crea un estado nuevo en lugar de modificar el anterior.
    /// Uso: antes de aplicar una operación, Push(nombre, estadoActual); para deshacer, TryUndo(estadoActual, ...).
    /// </summary>
    public sealed class UndoRedoStack<T> where T : class
    {
        sealed class Item { public string Name; public T State; public long Size; }

        readonly List<Item> undo = new List<Item>();
        readonly List<Item> redo = new List<Item>();
        readonly Func<T, long> sizeOf;
        long undoBytes;

        /// <summary>Máximo de pasos guardados (los más viejos se descartan).</summary>
        public int MaxItems { get; set; }
        /// <summary>Memoria aproximada máxima de lo guardado, en bytes (0 = sin límite). Siempre queda al menos un paso.</summary>
        public long MaxBytes { get; set; }

        public event EventHandler Changed;

        public UndoRedoStack(Func<T, long> sizeOf = null, int maxItems = 50, long maxBytes = 0)
        {
            this.sizeOf = sizeOf;
            MaxItems = maxItems;
            MaxBytes = maxBytes;
        }

        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public int UndoCount { get { return undo.Count; } }
        public int RedoCount { get { return redo.Count; } }
        public string NextUndoName { get { return undo.Count > 0 ? undo[undo.Count - 1].Name : null; } }
        public string NextRedoName { get { return redo.Count > 0 ? redo[redo.Count - 1].Name : null; } }

        long Size(T s) { return sizeOf == null || s == null ? 0 : sizeOf(s); }

        /// <summary>Se llama ANTES de aplicar una operación, con el estado al que se volvería al deshacer. Borra lo que había para rehacer.</summary>
        public void Push(string name, T before)
        {
            var it = new Item { Name = name, State = before, Size = Size(before) };
            undo.Add(it);
            undoBytes += it.Size;
            redo.Clear();
            Trim();
            OnChanged();
        }

        /// <summary>Deshace el último paso. 'current' es el estado actual (queda disponible para rehacer).</summary>
        public bool TryUndo(T current, out T previous, out string name)
        {
            previous = null; name = null;
            if (undo.Count == 0) return false;
            var it = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            undoBytes -= it.Size;
            redo.Add(new Item { Name = it.Name, State = current, Size = Size(current) });
            previous = it.State; name = it.Name;
            OnChanged();
            return true;
        }

        /// <summary>Rehace el último paso deshecho. 'current' es el estado actual (queda disponible para deshacer).</summary>
        public bool TryRedo(T current, out T next, out string name)
        {
            next = null; name = null;
            if (redo.Count == 0) return false;
            var it = redo[redo.Count - 1];
            redo.RemoveAt(redo.Count - 1);
            var back = new Item { Name = it.Name, State = current, Size = Size(current) };
            undo.Add(back);
            undoBytes += back.Size;
            next = it.State; name = it.Name;
            Trim();
            OnChanged();
            return true;
        }

        public void Clear()
        {
            undo.Clear(); redo.Clear(); undoBytes = 0;
            OnChanged();
        }

        void Trim()
        {
            while (undo.Count > 1 && ((MaxItems > 0 && undo.Count > MaxItems) || (MaxBytes > 0 && undoBytes > MaxBytes)))
            {
                undoBytes -= undo[0].Size;
                undo.RemoveAt(0);
            }
        }

        void OnChanged() { var h = Changed; if (h != null) h(this, EventArgs.Empty); }
    }

    /// <summary>
    /// Historial de deshacer / rehacer para UNA malla que se va editando (módulo de edición de mallas, férulas, etc.).
    /// Las operaciones de MeshOps devuelven mallas nuevas, así que cada paso del historial es solo una referencia.
    /// </summary>
    public sealed class MeshHistory
    {
        readonly UndoRedoStack<TriMesh> stack;

        public TriMesh Current { get; private set; }
        public event EventHandler Changed;

        public MeshHistory(TriMesh initial = null, int maxItems = 30, long maxBytes = 800L * 1024 * 1024)
        {
            stack = new UndoRedoStack<TriMesh>(m => (long)m.V.Count * 12 + (long)m.T.Count * 4, maxItems, maxBytes);
            Current = initial;
        }

        void RaiseChanged() { var h = Changed; if (h != null) h(this, EventArgs.Empty); }

        public bool CanUndo { get { return stack.CanUndo; } }
        public bool CanRedo { get { return stack.CanRedo; } }
        public string UndoName { get { return stack.NextUndoName; } }
        public string RedoName { get { return stack.NextRedoName; } }

        /// <summary>Empieza de cero con otra malla (borra el historial).</summary>
        public void Reset(TriMesh mesh)
        {
            Current = mesh;
            stack.Clear();
            RaiseChanged();
        }

        /// <summary>Reemplaza la malla actual por 'result' y lo anota como un paso.</summary>
        public TriMesh Set(string name, TriMesh result)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (ReferenceEquals(result, Current)) return Current;
            if (Current != null) stack.Push(name, Current);
            Current = result;
            RaiseChanged();
            return Current;
        }

        /// <summary>Aplica una operación (que debe devolver una malla nueva) y la anota como un paso.</summary>
        public TriMesh Apply(string name, Func<TriMesh, TriMesh> op)
        {
            if (Current == null) throw new InvalidOperationException("No hay malla cargada.");
            return Set(name, op(Current));
        }

        /// <summary>Igual que Apply pero calcula en otro hilo, para no congelar la ventana.</summary>
        public async Task<TriMesh> ApplyAsync(string name, Func<TriMesh, TriMesh> op)
        {
            if (Current == null) throw new InvalidOperationException("No hay malla cargada.");
            var src = Current;
            var res = await Task.Run(() => op(src));
            if (!ReferenceEquals(src, Current)) throw new InvalidOperationException("La malla cambió mientras se calculaba la operación.");
            return Set(name, res);
        }

        public bool Undo()
        {
            TriMesh prev; string name;
            if (!stack.TryUndo(Current, out prev, out name)) return false;
            Current = prev;
            RaiseChanged();
            return true;
        }

        public bool Redo()
        {
            TriMesh next; string name;
            if (!stack.TryRedo(Current, out next, out name)) return false;
            Current = next;
            RaiseChanged();
            return true;
        }
    }
}
