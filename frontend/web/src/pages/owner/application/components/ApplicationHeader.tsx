import { useTranslation } from "react-i18next";
import { useAuth } from "@/shared/auth/authSlice";
import { SignOutButton } from "@/shared/auth/SignOutButton";
import { SimpleHeader } from "@/shared/ui/simple-header";
import { SmallButton } from "@/shared/ui/small-button";

export function ApplicationHeader({ text }: { text?: string }) {
  const { t } = useTranslation();
  const { user } = useAuth();

  return (
    <SimpleHeader>
      <span className="text-sm text-text-secondary">{text}</span>
      {user?.roles.includes("Owner") && (
        <SmallButton variant="outline" to="/owner/staff">
          {t("owner.application.panel")}
        </SmallButton>
      )}
      <SignOutButton />
    </SimpleHeader>
  );
}
