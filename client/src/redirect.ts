import { broadcastResponseToMainFrame } from '@azure/msal-browser/redirect-bridge'

// The sign-in iframe lands here. MSAL waits for this page to hand the response back to the app.
broadcastResponseToMainFrame().catch((error) => console.error('Passing the sign-in response back failed', error))
