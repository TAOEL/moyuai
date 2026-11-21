<?xml version="1.0" encoding="UTF-8"?>
<xsl:stylesheet version="1.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:frmwrk="Corel Framework Data"
                exclude-result-prefixes="frmwrk">
  <xsl:output method="xml" encoding="UTF-8" indent="yes"/>

  <frmwrk:uiconfig>
    <frmwrk:applicationInfo userConfiguration="true" />
  </frmwrk:uiconfig>

  <xsl:template match="node()|@*">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
    </xsl:copy>
  </xsl:template>

  <xsl:template match="uiConfig/items">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <itemData guid="4f8774cd-7d61-4f13-9813-e4f77e5d6a02"
                noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('4f8774cd-7d61-4f13-9813-e4f77e5d6a01')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DESIGN STUDIO 0.1.0"
                enable="true"/>
      <itemData guid="4f8774cd-7d61-4f13-9813-e4f77e5d6a03"
                type="wpfhost"
                hostedType="Addons\DesignStudioPoc\DesignStudio.Cdr2024.dll,DesignStudio.Cdr2024.Addon.DockerEntry"
                enable="true"/>
    </xsl:copy>
  </xsl:template>

  <xsl:template match="uiConfig/dockers">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <dockerData guid="4f8774cd-7d61-4f13-9813-e4f77e5d6a01"
                  userCaption="DESIGN STUDIO 0.1.0"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="4f8774cd-7d61-4f13-9813-e4f77e5d6a03"/>
        </container>
      </dockerData>
    </xsl:copy>
  </xsl:template>
</xsl:stylesheet>
