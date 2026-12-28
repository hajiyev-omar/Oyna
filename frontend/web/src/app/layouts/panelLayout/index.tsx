import { Dialog } from "@base-ui/react/dialog";
import { Menu, X } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Outlet } from "react-router";
import { Logo } from "@/shared/ui/logo";
import { Sidebar, type PanelProps } from "./Sidebar";

// The frame of every panel: the menu on the left and the page.
export function PanelLayout(props: PanelProps) {
  return (
    <div className="flex min-h-dvh flex-col lg:flex-row">
      <aside className="sticky top-0 hidden h-dvh w-68 shrink-0 lg:block">
        <Sidebar {...props} />
      </aside>

      <header className="sticky top-0 z-10 flex h-14 items-center gap-2 bg-ink px-2 text-on-ink lg:hidden">
        <MenuDrawer {...props} />
        <Logo />
      </header>

      <main className="min-w-0 flex-1 px-4 py-6 sm:px-6 lg:px-10 lg:py-8">
        <Outlet />
      </main>
    </div>
  );
}

function MenuDrawer(props: PanelProps) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);

  return (
    <Dialog.Root open={open} onOpenChange={setOpen}>
      <Dialog.Trigger aria-label={t("admin.menu")} className="flex size-11 items-center justify-center">
        <Menu className="size-6" />
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Backdrop className="fixed inset-0 z-20 bg-ink/50 transition-opacity data-ending-style:opacity-0 data-starting-style:opacity-0" />
        <Dialog.Popup
          aria-label={t("admin.menu")}
          className="fixed inset-y-0 left-0 z-20 w-72 max-w-[85vw] transition-transform outline-none data-ending-style:-translate-x-full data-starting-style:-translate-x-full"
        >
          <Sidebar {...props} onNavigate={() => setOpen(false)} />
          <Dialog.Close
            aria-label={t("common.close")}
            className="absolute top-5 right-2 flex size-11 items-center justify-center text-on-ink-muted"
          >
            <X className="size-5" />
          </Dialog.Close>
        </Dialog.Popup>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
