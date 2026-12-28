import { useTranslation } from "react-i18next";
import { useSignOutMutation } from "@/shared/api/authApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { SimpleHeader } from "@/shared/ui/simple-header";
import { SmallButton } from "@/shared/ui/small-button";

export function ApplicationHeader({ text }: { text?: string }) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [signOut, { isLoading, error }] = useSignOutMutation();

  return (
    <SimpleHeader>
      <ErrorText error={error} />
      <span className="text-sm text-text-secondary">{text}</span>
      {user?.roles.includes("Owner") && (
        <SmallButton variant="outline" to="/owner/staff">
          {t("owner.application.panel")}
        </SmallButton>
      )}
      <SmallButton
        variant="outline"
        disabled={isLoading}
        onClick={() => signOut()}
      >
        {t("common.signOut")}
      </SmallButton>
    </SimpleHeader>
  );
}
