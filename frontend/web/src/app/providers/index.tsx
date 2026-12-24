import { RouterProvider } from "react-router/dom";
import { router } from "@/app/router/router"

export default function AppProviders() {
    return (<RouterProvider router={router} />)
}