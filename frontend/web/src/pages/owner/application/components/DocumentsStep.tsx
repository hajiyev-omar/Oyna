import { useTranslation } from "react-i18next";
import type { FieldRequestFile } from "@/shared/api/types";
import { documentKinds } from "../form";
import { DocumentRow } from "./DocumentRow";

export function DocumentsStep({
  documents,
}: {
  documents: FieldRequestFile[];
}) {
  const { t } = useTranslation();

  return (
    <div className="flex flex-col gap-3.5">
      <p className="text-sm text-text-secondary">
        {t("owner.application.documentsHint")}
      </p>
      {documentKinds.map((kind) => (
        <DocumentRow
          key={kind}
          kind={kind}
          file={documents.find((file) => file.kind === kind)}
        />
      ))}
    </div>
  );
}
